using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text.Json;

namespace Turna.Core;

internal sealed class DnsFailure : IOException;
internal sealed class TcpFailure : IOException;

internal interface IDialer
{
    void ResetNetwork() { }
    ValueTask<Stream> OpenAsync(string host, Route route, CancellationToken ct, int port = 443);
}

internal sealed class Dialer : IDialer, IDisposable
{
    private readonly HttpClient? doh;
    private readonly record struct Entry(long Until, IPAddress[] Addresses);
    private ConcurrentDictionary<(string, bool), Entry> currentCache = new();

    // An in-flight DNS response from the previous network must not refill the new cache.
    public void ResetNetwork() => Interlocked.Exchange(ref currentCache, new());

    public Dialer(Resolver resolver)
    {
        if (resolver == Resolver.SystemOnly) return;
        var google = resolver == Resolver.Google;
        var bootstrap = IPAddress.Parse(google ? "8.8.8.8" : "1.1.1.1");
        var handler = new SocketsHttpHandler
        {
            UseProxy = false, UseCookies = false, AllowAutoRedirect = false,
            PooledConnectionLifetime = TimeSpan.FromMinutes(3),
            ConnectCallback = (_, token) => ConnectAsync(bootstrap, token)
        };
        doh = new HttpClient(handler)
        {
            BaseAddress = new Uri(google ? "https://dns.google/resolve" : "https://cloudflare-dns.com/dns-query"),
            Timeout = TimeSpan.FromSeconds(4),
            MaxResponseContentBufferSize = 64 * 1024
        };
        doh.DefaultRequestHeaders.Accept.ParseAdd("application/dns-json");
    }

    public async ValueTask<Stream> OpenAsync(string host, Route route, CancellationToken ct, int port = 443)
    {
        var encrypted = route is Route.SecureDns or Route.SecureSplit or Route.SecureRecords;
        var cache = Volatile.Read(ref currentCache);
        var key = (host, encrypted);
        if (!cache.TryGetValue(key, out var entry) || entry.Until <= Environment.TickCount64)
        {
            entry = await ResolveAsync(host, encrypted, ct).ConfigureAwait(false);
            if (cache.Count > 512) cache.Clear();
            if (entry.Until > Environment.TickCount64) cache[key] = entry;
        }

        try
        {
            var stream = await RaceAsync(entry.Addresses, port, ct).ConfigureAwait(false);
            return route switch
            {
                Route.SecureSplit or Route.SystemSplit => new OpeningStream(stream, host),
                Route.SecureRecords or Route.SystemRecords => new OpeningStream(stream, host, records: true),
                _ => stream
            };
        }
        catch when (!ct.IsCancellationRequested)
        {
            cache.TryRemove(new KeyValuePair<(string, bool), Entry>(key, entry));
            throw;
        }
    }

    private async Task<Entry> ResolveAsync(string host, bool encrypted, CancellationToken ct)
    {
        try
        {
            IPAddress[] addresses;
            int seconds = 45;
            if (encrypted)
            {
                var a = QueryAsync(host, 1, ct);
                var aaaa = QueryAsync(host, 28, ct);
                await Task.WhenAll(a, aaaa).ConfigureAwait(false);
                var records = a.Result.Concat(aaaa.Result).ToArray();
                if (records.Length == 0) throw new DnsFailure();
                seconds = Math.Clamp(records.Min(r => r.Time), 0, 300);
                addresses = records.Select(r => r.Address).ToArray();
            }
            else
            {
                addresses = await Dns.GetHostAddressesAsync(host + ".", ct).ConfigureAwait(false);
            }
            var valid = addresses.Where(Domains.IsPublic).Distinct().ToArray();
            if (valid.Length == 0) throw new DnsFailure();
            return new(Environment.TickCount64 + seconds * 1000L, valid);
        }
        catch (Exception ex) when (ex is SocketException or HttpRequestException or ArgumentException)
        {
            throw new DnsFailure();
        }
    }

    private async Task<(IPAddress Address, int Time)[]> QueryAsync(string host, int type, CancellationToken ct)
    {
        try
        {
            if (doh == null) throw new DnsFailure();
            var body = await doh.GetByteArrayAsync($"?name={Uri.EscapeDataString(host)}&type={type}", ct)
                .ConfigureAwait(false);
            return ParseResponse(body, type);
        }
        catch (Exception e) when (!ct.IsCancellationRequested &&
            e is JsonException or InvalidOperationException or HttpRequestException or OperationCanceledException or FormatException)
        {
            // A missing AAAA answer must not discard a working A answer, or vice versa.
            return [];
        }
    }

    internal static (IPAddress Address, int Time)[] ParseResponse(byte[] json, int type)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 10 });
        var root = doc.RootElement;
        if (!root.TryGetProperty("Status", out var status) || status.GetInt32() != 0 ||
            !root.TryGetProperty("Answer", out var answers)) return [];
        var result = new List<(IPAddress, int)>();
        foreach (var item in answers.EnumerateArray())
        {
            if (!item.TryGetProperty("type", out var t) || !t.TryGetInt32(out var n) || n != type
                || !item.TryGetProperty("data", out var data) || !IPAddress.TryParse(data.GetString(), out var ip)
                || (type == 1) != (ip.AddressFamily == AddressFamily.InterNetwork)
                || !Domains.IsPublic(ip)) continue;
            int ttl = item.TryGetProperty("TTL", out var v) && v.TryGetInt32(out var life) ? life : 0;
            result.Add((ip, ttl));
        }
        return [.. result];
    }

    private static async ValueTask<Stream> ConnectAsync(IPAddress ip, CancellationToken ct, int port = 443)
    {
        if (!Domains.IsPublic(ip)) throw new TcpFailure();
        var socket = new Socket(ip.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            // Use the address we checked, never a second name lookup.
            await socket.ConnectAsync(new IPEndPoint(ip, port), ct).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private static async Task<Stream> RaceAsync(IPAddress[] addresses, int port, CancellationToken ct)
    {
        using var race = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var v4 = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetwork).Take(2).ToArray();
        var v6 = addresses.Where(a => a.AddressFamily == AddressFamily.InterNetworkV6).Take(2).ToArray();
        var order = v4.Take(1).Concat(v6.Take(1)).Concat(v4.Skip(1)).Concat(v6.Skip(1));

        async Task<Stream?> TryAsync(IPAddress ip, int index)
        {
            try
            {
                if (index != 0) await Task.Delay(index * 220, race.Token).ConfigureAwait(false);
                return await ConnectAsync(ip, race.Token, port).ConfigureAwait(false);
            }
            catch (Exception e) when (e is SocketException or OperationCanceledException) { return null; }
        }

        var pending = order.Select(TryAsync).ToList();
        try
        {
            while (pending.Count != 0)
            {
                var ready = await Task.WhenAny(pending).ConfigureAwait(false);
                pending.Remove(ready);
                if (await ready.ConfigureAwait(false) is { } stream) return stream;
            }
            ct.ThrowIfCancellationRequested();
            throw new TcpFailure();
        }
        finally
        {
            race.Cancel();
            foreach (var task in pending) (await task.ConfigureAwait(false))?.Dispose();
        }
    }

    public void Dispose() => doh?.Dispose();
}
