using System.Buffers;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Turna.Core;

public readonly record struct Traffic(int Active, long Opened, long Bytes, long Failed);
public readonly record struct VoiceTraffic(int Active, long Opened, long Failed);
public readonly record struct DesktopTraffic(long UpdateReplies, long DownloadReplies, long AppReplies,
    long GatewayReplies, int ActiveGateways, long Failed);

public sealed partial class Session : IAsyncDisposable
{
    public const int DefaultPort = 17653;
    private const int Limit = 128;
    private readonly Scope scope;
    private readonly IDialer dialer;
    private readonly Routes routes;
    private readonly CancellationTokenSource stop = new();
    private readonly TcpListener listener;
    private readonly HashSet<Task> clients = [];
    private Task? pump, desktopPump;
    private TcpListener? desktop;
    private readonly object sync = new();
    private int active;
    private long opened, bytes, failed;
    private int voiceActive;
    private long voiceOpened, voiceFailed;
    private long updateReplies, downloadReplies, appReplies, gatewayReplies, desktopFailures;
    private int activeGateways;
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
    public bool IncludesDiscord => scope.HasDiscord;
    internal CancellationToken Lifetime => stop.Token;
    public string PacUrl => $"http://127.0.0.1:{Port}/turna.pac";
    public VoiceTraffic Voice => new(Volatile.Read(ref voiceActive), Interlocked.Read(ref voiceOpened),
        Interlocked.Read(ref voiceFailed));
    public DesktopTraffic Desktop => new(Interlocked.Read(ref updateReplies), Interlocked.Read(ref downloadReplies),
        Interlocked.Read(ref appReplies), Interlocked.Read(ref gatewayReplies),
        Volatile.Read(ref activeGateways), Interlocked.Read(ref desktopFailures));
    public Traffic Traffic => new(Volatile.Read(ref active), Interlocked.Read(ref opened),
        Interlocked.Read(ref bytes), Interlocked.Read(ref failed));

    public void InvalidateNetwork()
    {
        ObjectDisposedException.ThrowIf(disposed != 0, this);
        routes.ResetNetwork();
    }

    public async Task<Result[]> CheckAsync(IProgress<Result>? progress = null, bool refresh = false)
    {
        ObjectDisposedException.ThrowIf(disposed != 0, this);
        if (refresh) InvalidateNetwork();
        return await Task.WhenAll(scope.Targets.Select(async target =>
        {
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
        pump = AcceptAsync(listener, false, stop.Token);
    }

    // An isolated local port keeps browser checks and the CDN benchmark out of desktop status.
    // It shares the existing route cache but can only connect to the Discord allowlist.
    public int StartDesktop()
    {
        lock (sync)
        {
            ObjectDisposedException.ThrowIf(disposed != 0, this);
            if (pump == null || !scope.HasDiscord) throw new InvalidOperationException("Discord oturumu açık değil.");
            if (desktop == null)
            {
                var local = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
                local.Start(64);
                desktop = local;
                desktopPump = AcceptAsync(local, true, stop.Token);
            }
            return ((IPEndPoint)desktop.LocalEndpoint).Port;
        }
    }

    private async Task AcceptAsync(TcpListener socket, bool desktopOnly, CancellationToken ct, Route? updateRoute = null)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await socket.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch (Exception e) when (ct.IsCancellationRequested && e is OperationCanceledException
                or ObjectDisposedException or SocketException) { break; }
            catch (SocketException) { await Task.Delay(100).ConfigureAwait(false); continue; }
            lock (sync)
            {
                clients.RemoveWhere(task => task.IsCompleted);
                if (clients.Count >= Limit) { client.Dispose(); continue; }
                clients.Add(ServeAsync(client, desktopOnly, ct, updateRoute));
            }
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

    internal static (string Host, int Port)? Destination(string line)
    {
        var parts = line.Split(' ');
        if (parts.Length != 3 || parts[0] != "CONNECT" || parts[2] is not ("HTTP/1.0" or "HTTP/1.1")) return null;
        int separator = parts[1].LastIndexOf(':');
        if (separator <= 0) return null;
        int port = parts[1][(separator + 1)..] switch { "443" => 443, "2048" => 2048, _ => 0 };
        if (port == 0) return null;
        string raw = parts[1][..separator];
        if (raw.Any(c => c > 127)) return null;
        try
        {
            var host = Domains.Normalize(raw);
            return port == 443 || Scope.IsVoiceHost(host) ? (host, port) : null;
        }
        catch (FormatException) { return null; }
    }

    private async Task ServeAsync(TcpClient client, bool desktopOnly, CancellationToken ct, Route? updateRoute)
    {
        using var owner = client;
        using var handshake = CancellationTokenSource.CreateLinkedTokenSource(ct);
        bool connected = false, voice = false, voiceReplied = false, gateway = false;
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var token = handshake.Token;
            (string Host, int Port) target;
            if (updateRoute.HasValue)
            {
                // This listener carries the native updater's TLS stream, never HTTP proxy requests.
                target = (UpdateBridge.Host, 443);
            }
            else
            {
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
                var allowed = desktopOnly ? Scope.Desktop : scope;
                int localPort = ((IPEndPoint)client.Client.LocalEndPoint!).Port;
                if (lines[0] == "GET /turna.pac HTTP/1.1" &&
                    lines.Count(l => l.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)) == 1 &&
                    lines.Contains($"Host: 127.0.0.1:{localPort}", StringComparer.OrdinalIgnoreCase))
                {
                    await ReplyAsync(stream, "200 OK", token, allowed.CreatePac(localPort));
                    return;
                }
                if (Destination(lines[0]) is not { } parsed || !allowed.Allows(parsed.Host, parsed.Port))
                {
                    await ReplyAsync(stream, "403 Forbidden", token);
                    return;
                }
                target = parsed;
            }
            voice = scope.HasDiscord && Scope.IsVoiceHost(target.Host);
            handshake.CancelAfter(TimeSpan.FromSeconds(45));
            Stream remote;
            try
            {
                remote = updateRoute is { } route
                    ? await dialer.OpenAsync(UpdateBridge.Host, route, token).ConfigureAwait(false)
                    : await routes.OpenAsync(target.Host, token, target.Port).ConfigureAwait(false);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or OperationCanceledException or SocketException)
            {
                Interlocked.Increment(ref failed);
                if (desktopOnly) Interlocked.Increment(ref desktopFailures);
                if (voice) Interlocked.Increment(ref voiceFailed);
                if (!updateRoute.HasValue) await ReplyAsync(stream, "502 Bad Gateway", ct);
                return;
            }
            using (remote)
            {
                if (!updateRoute.HasValue)
                    await stream.WriteAsync("HTTP/1.1 200 Connection Established\r\n\r\n"u8.ToArray(), token);
                handshake.CancelAfter(Timeout.Infinite);
                connected = true;
                Interlocked.Increment(ref active);
                Interlocked.Increment(ref opened);
                using var pair = CancellationTokenSource.CreateLinkedTokenSource(ct);
                var up = TransferAsync(stream, remote, pair.Token);
                void OnReply()
                {
                    if (voice)
                    {
                        voiceReplied = true;
                        Interlocked.Increment(ref voiceActive);
                        Interlocked.Increment(ref voiceOpened);
                    }
                    if (!desktopOnly) return;
                    switch (target.Host)
                    {
                        case "updates.discord.com": Interlocked.Increment(ref updateReplies); break;
                        case "stable.dl2.discordapp.net": Interlocked.Increment(ref downloadReplies); break;
                        case "discord.com": Interlocked.Increment(ref appReplies); break;
                        case "gateway.discord.gg":
                            gateway = true;
                            Interlocked.Increment(ref activeGateways);
                            Interlocked.Increment(ref gatewayReplies);
                            break;
                    }
                }
                var down = TransferAsync(remote, stream, pair.Token, desktopOnly || voice ? OnReply : null);
                var done = await Task.WhenAny(up, down).ConfigureAwait(false);
                if (done.IsFaulted || done == down) pair.Cancel();
                else pair.CancelAfter(TimeSpan.FromSeconds(3));
                await Task.WhenAll(up, down).ConfigureAwait(false);
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException
            or ObjectDisposedException) { /* Client disconnect or session stop. */ }
        finally
        {
            if (connected) Interlocked.Decrement(ref active);
            if (voiceReplied) Interlocked.Decrement(ref voiceActive);
            else if (connected && voice && !ct.IsCancellationRequested) Interlocked.Increment(ref voiceFailed);
            if (gateway) Interlocked.Decrement(ref activeGateways);
        }
    }

    private async Task TransferAsync(Stream from, Stream to, CancellationToken ct, Action? firstWrite = null)
    {
        var buffer = ArrayPool<byte>.Shared.Rent(32768);
        try
        {
            int size;
            while ((size = await from.ReadAsync(buffer, ct).ConfigureAwait(false)) != 0)
            {
                await to.WriteAsync(buffer.AsMemory(0, size), ct).ConfigureAwait(false);
                firstWrite?.Invoke();
                firstWrite = null;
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
            if (bridge != null) await bridge.DisposeAsync().ConfigureAwait(false);
            listener.Stop();
            lock (sync) desktop?.Stop();
            if (pump != null) await pump.ConfigureAwait(false);
            if (desktopPump != null) await desktopPump.ConfigureAwait(false);
            await Task.WhenAll(clients).ConfigureAwait(false);
        }
        finally
        {
            routes.Dispose();
            (dialer as IDisposable)?.Dispose();
            stop.Dispose();
        }
    }
}
