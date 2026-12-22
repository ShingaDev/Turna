using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Turna.Core;

public readonly record struct Traffic(int Active, long Opened, long Bytes, long Failed);

public sealed class Session : IAsyncDisposable
{
    public const int DefaultPort = 17653;
    private const int Limit = 128;
    private readonly Scope scope;
    private readonly IDialer dialer;
    private readonly Routes routes;
    private readonly CancellationTokenSource stop = new();
    private readonly TcpListener listener;
    private readonly HashSet<Task> clients = [];
    private Task? pump;
    private int active;
    private long opened, bytes, failed;
    private int disposed;

    public Session(Scope scope, Resolver resolver, int port = DefaultPort)
        : this(scope, resolver, port, new Dialer(resolver), null) { }

    internal Session(Scope scope, Resolver resolver, int port, IDialer dialer,
        Func<Target, Route, CancellationToken, Task<Attempt>>? measure)
    {
        this.scope = scope;
        this.dialer = dialer;
        routes = new(scope, resolver, dialer, measure ?? new Probes(dialer).MeasureAsync, stop.Token);
        listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
    }

    public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;
    public string PacUrl => $"http://127.0.0.1:{Port}/turna.pac";
    public Traffic Traffic => new(Volatile.Read(ref active), Interlocked.Read(ref opened),
        Interlocked.Read(ref bytes), Interlocked.Read(ref failed));

    public async Task<Result[]> CheckAsync(IProgress<Result>? progress = null, bool refresh = false)
    {
        ObjectDisposedException.ThrowIf(disposed != 0, this);
        return await Task.WhenAll(scope.Targets.Select(async target =>
        {
            if (refresh) routes.Forget(target.Host);
            var result = await routes.ResolveAsync(target.Host, stop.Token).ConfigureAwait(false);
            progress?.Report(result);
            return result;
        })).ConfigureAwait(false);
    }

    public void Start()
    {
        ObjectDisposedException.ThrowIf(disposed != 0, this);
        if (pump != null) throw new InvalidOperationException("Oturum zaten açık.");
        listener.Start(64);
        pump = AcceptAsync(stop.Token);
    }

    private async Task AcceptAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await listener.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch (Exception e) when (ct.IsCancellationRequested && e is OperationCanceledException
                or ObjectDisposedException or SocketException) { break; }
            catch (SocketException) { await Task.Delay(100).ConfigureAwait(false); continue; }
            clients.RemoveWhere(task => task.IsCompleted);
            if (clients.Count >= Limit) { client.Dispose(); continue; }
            clients.Add(ServeAsync(client, ct));
        }
    }

    private static async Task<int> HeaderAsync(Stream stream, byte[] header, CancellationToken ct)
    {
        int n = 0;
        while (n < header.Length)
        {
            int read = await stream.ReadAsync(header.AsMemory(n), ct).ConfigureAwait(false);
            if (read == 0) throw new EndOfStreamException();
            int previous = n;
            n += read;
            int start = Math.Max(0, previous - 3);
            int end = header.AsSpan(start, n - start).IndexOf("\r\n\r\n"u8);
            // CONNECT clients must wait for the response before sending TLS.
            if (end >= 0) return start + end + 4 == n ? n : -1;
        }
        return -1;
    }

    private static ValueTask ReplyAsync(Stream client, string status, CancellationToken ct, string? pac = null)
    {
        string body = pac == null ? "" : "Content-Type: application/x-ns-proxy-autoconfig\r\nCache-Control: no-store\r\n";
        string msg = $"HTTP/1.1 {status}\r\n{body}Connection: close\r\nContent-Length: {pac?.Length ?? 0}\r\n\r\n{pac}";
        return client.WriteAsync(Encoding.ASCII.GetBytes(msg), ct);
    }

    internal static string? Destination(string line)
    {
        var parts = line.Split(' ');
        if (parts.Length != 3 || parts[0] != "CONNECT" || parts[2] is not ("HTTP/1.0" or "HTTP/1.1")
            || !parts[1].EndsWith(":443", StringComparison.Ordinal)) return null;
        string raw = parts[1][..^4];
        if (raw.Any(c => c > 127)) return null;
        try { return Domains.Normalize(raw); }
        catch (FormatException) { return null; }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        using var owner = client;
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bool connected = false;
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var token = handshake.Token;
            handshake.CancelAfter(TimeSpan.FromSeconds(5));
            // Leave room to recognize the delimiter just beyond the 8 KiB limit.
            var header = new byte[8192 + 4];
            int size = await HeaderAsync(stream, header, token).ConfigureAwait(false);
            if (size is < 0 or > 8192)
            {
                await ReplyAsync(stream, "400 Bad Request", token);
                return;
            }
            var lines = Encoding.ASCII.GetString(header, 0, size).Split("\r\n");
            if (lines[0] == "GET /turna.pac HTTP/1.1" &&
                lines.Count(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) == 1 &&
                lines.Contains($"Host: 127.0.0.1:{Port}", StringComparer.OrdinalIgnoreCase))
            {
                await ReplyAsync(stream, "200 OK", token, scope.CreatePac(Port));
                return;
            }
            var host = Destination(lines[0]);
            if (host == null || !scope.Allows(host))
            {
                await ReplyAsync(stream, "403 Forbidden", token);
                return;
            }
            handshake.CancelAfter(TimeSpan.FromSeconds(45));
            Stream remote;
            try { remote = await routes.OpenAsync(host, token).ConfigureAwait(false); }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or OperationCanceledException or SocketException)
            {
                Interlocked.Increment(ref failed);
                await ReplyAsync(stream, "502 Bad Gateway", ct);
                return;
            }
            using (remote)
            {
                await stream.WriteAsync("HTTP/1.1 200 Connection Established\r\n\r\n"u8.ToArray(), token);
                handshake.CancelAfter(Timeout.Infinite);
                connected = true;
                Interlocked.Increment(ref active);
                Interlocked.Increment(ref opened);
                using var pair = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var up = TransferAsync(stream, remote, pair.Token);
                var down = TransferAsync(remote, stream, pair.Token);
                var done = await Task.WhenAny(up, down).ConfigureAwait(false);
                if (done.IsFaulted || done == down) pair.Cancel();
                else pair.CancelAfter(TimeSpan.FromSeconds(3));
                await Task.WhenAll(up, down).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or ObjectDisposedException) { /* Client disconnect or session stop. */ }
        finally { if (connected) Interlocked.Decrement(ref active); }
    }

    private async Task TransferAsync(Stream from, Stream to, CancellationToken ct)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(32768);
        try
        {
            int size;
            while ((size = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
            {
                await to.WriteAsync(buffer.AsMemory(0, size), ct).ConfigureAwait(false);
                Interlocked.Add(ref bytes, size);
            }
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref disposed, 1) != 0) return;
        try
        {
            await stop.CancelAsync().ConfigureAwait(false);
            listener.Stop();
            if (pump != null) await pump.ConfigureAwait(false);
            await Task.WhenAll(clients).ConfigureAwait(false);
        }
        finally
        {
            (dialer as IDisposable)?.Dispose();
            stop.Dispose();
        }
    }
}
