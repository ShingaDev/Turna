using System.Net;
using System.Net.WebSockets;
using Turna.Core;

internal static class Live
{
    public static async Task CheckAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        var ct = timeout.Token;
        foreach (var provider in new[] { Resolver.Cloudflare, Resolver.Google })
        {
            using var dialer = new Dialer(provider);
            var check = new Probes(dialer);
            foreach (var route in Enum.GetValues<Route>())
            {
                var probe = await check.MeasureAsync(Target.Custom("example.com"), route, ct);
                Console.WriteLine($"{provider,-11} example.com {route,-13} {probe.Outcome,-18} {probe.Http} {probe.Milliseconds} ms");
            }
        }

        await using var session = new Session(new Scope(true, true, "example.com"), Resolver.Cloudflare, 0);
        var results = await session.CheckAsync();
        foreach (var r in results)
            Console.WriteLine($"{r.Target.Host,-26} {string.Join(" | ", r.Attempts)}");
        session.Start();
        using var http = new HttpClient(new HttpClientHandler
        {
            UseProxy = true, Proxy = new WebProxy($"http://127.0.0.1:{session.Port}"), AllowAutoRedirect = false
        });
        using var response = await http.GetAsync("https://example.com/", ct);
        response.EnsureSuccessStatusCode();
        using var api = await http.GetAsync("https://discord.com/api/v10/gateway", ct);
        api.EnsureSuccessStatusCode();
        if (!await Probes.IsGatewayAsync(await api.Content.ReadAsStreamAsync(ct), ct) || session.Traffic.Opened != 2)
            throw new Exception("CONNECT relay was not validated.");
        using var socket = new ClientWebSocket();
        socket.Options.Proxy = new WebProxy($"http://127.0.0.1:{session.Port}");
        await socket.ConnectAsync(new Uri("wss://gateway.discord.gg/?v=10&encoding=json"), ct);
        if (socket.State != WebSocketState.Open || session.Traffic.Opened < 3)
            throw new Exception("WebSocket did not use the local relay.");
        await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "", ct);
        Console.WriteLine($"Live CONNECT OK: {session.Traffic}");
    }
}
