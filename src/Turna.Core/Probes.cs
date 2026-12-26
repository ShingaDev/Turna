using System.Diagnostics;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Authentication;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Turna.Core;

public sealed record Attempt(Route Route, Outcome Outcome, long Milliseconds, int? Http = null)
{
    public bool TransportOk => Outcome is Outcome.Ready or Outcome.HttpStatus or Outcome.UnexpectedContent;
}

public sealed record RouteChoice(Route Route, int Successes, int Count, double? MedianMilliseconds);

public sealed record Result(Target Target, IReadOnlyList<Attempt> Attempts)
{
    public IReadOnlyList<RouteChoice> Choices { get; init; } = [];
    public Attempt Selected { get; init; } = Attempts[^1];
    // Existing callers use Last for the active route. Parallel probes can finish out of order.
    public Attempt Last => Selected;
    public bool Ready => Last.Outcome == Outcome.Ready;
}

public static class Report
{
    // Build a new object from an allowlist. Never export a URL, error message, IP, or custom host.
    public static string Export(IEnumerable<Result> results, Resolver resolver, bool? otherToolDetected = null)
    {
        var data = new
        {
            schema = 1,
            resolver,
            otherToolDetected,
            targets = results.Select(r => new
            {
                service = r.Target.Service,
                test = r.Target.Check,
                r.Ready,
                selected = r.Selected.Route,
                tlsChoices = r.Choices.Select(c => new { c.Route, c.Successes, c.Count, c.MedianMilliseconds }),
                attempts = r.Attempts.Select(a => new { a.Route, a.Outcome, a.Http, a.Milliseconds })
            })
        };
        return JsonSerializer.Serialize(data, new JsonSerializerOptions
        {
            WriteIndented = true, Converters = { new JsonStringEnumConverter() }
        });
    }
}

internal sealed class Probes(IDialer dialer)
{
    public async Task<Attempt> MeasureAsync(Target target, Route route, CancellationToken ct)
    {
        var watch = Stopwatch.StartNew();
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(6));
        var token = budget.Token;
        Attempt Done(Outcome outcome, int? http = null) => new(route, outcome, watch.ElapsedMilliseconds, http);
        try
        {
            if (target.Check == Check.Tls)
            {
                using var stream = await dialer.OpenAsync(target.Host, route, token, target.Port).ConfigureAwait(false);
                using var tls = new SslStream(stream);
                await tls.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = target.Host }, token)
                    .ConfigureAwait(false);
                return Done(Outcome.Ready);
            }

            using var handler = new SocketsHttpHandler
            {
                ConnectCallback = (_, t) => dialer.OpenAsync(target.Host, route, t, target.Port),
                UseProxy = false, AllowAutoRedirect = false, UseCookies = false,
                MaxResponseHeadersLength = 32, MaxResponseDrainSize = 0
            };

            if (target.Check == Check.Socket)
            {
                using var invoker = new HttpMessageInvoker(handler, disposeHandler: false);
                using var ws = new ClientWebSocket();
                ws.Options.CollectHttpResponseDetails = true;
                try
                {
                    await ws.ConnectAsync(new Uri($"wss://{target.Host}:{target.Port}{target.Path}"), invoker, token)
                        .ConfigureAwait(false);
                    await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", token).ConfigureAwait(false);
                    return Done(Outcome.Ready, 101);
                }
                catch (WebSocketException) when ((int)ws.HttpStatusCode >= 200)
                {
                    return Done(Outcome.HttpStatus, (int)ws.HttpStatusCode);
                }
            }

            using var client = new HttpClient(handler, disposeHandler: false);
            using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{target.Host}:{target.Port}{target.Path}");
            using var reply = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token)
                .ConfigureAwait(false);
            int code = (int)reply.StatusCode;
            if (!reply.IsSuccessStatusCode) return Done(Outcome.HttpStatus, code);
            if (target.Check == Check.Avatar)
            {
                if (reply.Content.Headers.ContentType?.MediaType != "image/png" || reply.Content.Headers.ContentLength > 1024 * 1024)
                    return Done(Outcome.UnexpectedContent, code);
                using var body = await reply.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                byte[] header = new byte[16];
                if (await body.ReadAtLeastAsync(header, header.Length, false, token).ConfigureAwait(false) < header.Length
                    || !HasPngHeader(header))
                    return Done(Outcome.UnexpectedContent, code);
            }
            if (target.Check == Check.Manifest)
            {
                if (reply.Content.Headers.ContentType?.MediaType != "application/json")
                    return Done(Outcome.UnexpectedContent, code);
                using var body = await reply.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                if (!await IsManifestAsync(body, token).ConfigureAwait(false)) return Done(Outcome.UnexpectedContent, code);
            }
            if (target.Check == Check.GatewayApi)
            {
                using var body = await reply.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
                if (!await IsGatewayAsync(body, token).ConfigureAwait(false))
                    return Done(Outcome.UnexpectedContent, code);
            }
            return Done(Outcome.Ready, code);
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or HttpRequestException
            or SocketException or AuthenticationException or WebSocketException)
        {
            ct.ThrowIfCancellationRequested();
            if (budget.IsCancellationRequested || ex is OperationCanceledException) return Done(Outcome.Timeout);
            for (Exception? e = ex; e != null; e = e.InnerException)
            {
                if (e is DnsFailure) return Done(Outcome.Dns);
                if (e is TcpFailure or SocketException) return Done(Outcome.Tcp);
                if (e is AuthenticationException) return Done(Outcome.Certificate);
            }
            return Done(ex is WebSocketException ? Outcome.Socket : Outcome.Transport);
        }
    }

    internal static bool HasPngHeader(ReadOnlySpan<byte> body) =>
        body.StartsWith<byte>([0x89, 80, 78, 71, 13, 10, 26, 10, 0, 0, 0, 13, 73, 72, 68, 82]);

    internal static async Task<bool> IsManifestAsync(Stream body, CancellationToken ct)
    {
        // No installation identifier or account information. Never follow a package URL here.
        var buffer = new byte[65537];
        int length = await body.ReadAtLeastAsync(buffer, buffer.Length, false, ct).ConfigureAwait(false);
        if (length == buffer.Length) return false;
        try
        {
            using var json = JsonDocument.Parse(buffer.AsMemory(0, length), new JsonDocumentOptions { MaxDepth = 24 });
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("full", out var full) && full.ValueKind == JsonValueKind.Object &&
                full.TryGetProperty("host_version", out var version) && version.ValueKind == JsonValueKind.Array &&
                version.GetArrayLength() == 3 && version.EnumerateArray().All(x =>
                    x.ValueKind == JsonValueKind.Number && x.TryGetUInt32(out _)) &&
                full.TryGetProperty("url", out var uri) && uri.ValueKind == JsonValueKind.String &&
                Uri.TryCreate(uri.GetString(), UriKind.Absolute, out var url) &&
                url is { Scheme: "https", Port: 443, UserInfo: "" } &&
                url.Host.EndsWith(".discordapp.net", StringComparison.Ordinal) &&
                url.AbsolutePath.StartsWith("/distro/app/stable/win/x64/", StringComparison.Ordinal);
        }
        catch (JsonException) { return false; }
    }

    internal static async Task<bool> IsGatewayAsync(Stream body, CancellationToken ct)
    {
        var buffer = new byte[4097];
        int length = await body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, ct);
        if (length == buffer.Length) return false;
        try
        {
            using var json = JsonDocument.Parse(buffer.AsMemory(0, length));
            return json.RootElement.ValueKind == JsonValueKind.Object &&
                json.RootElement.TryGetProperty("url", out var uri) && uri.ValueKind == JsonValueKind.String &&
                Uri.TryCreate(uri.GetString(), UriKind.Absolute, out var url) &&
                url is { Scheme: "wss", Host: "gateway.discord.gg", Port: 443, UserInfo: "" };
        }
        catch (JsonException) { return false; }
    }
}
