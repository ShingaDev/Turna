using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Turna.Core;

internal static partial class Suite
{
    // Only the test assembly can supply a local destination.
    private sealed class LocalDialer(int localPort) : IDialer
    {
        public int LastPort { get; private set; }
        public string? LastHost { get; private set; }
        public async ValueTask<Stream> OpenAsync(string host, Route route, CancellationToken ct, int port = 443)
        {
            LastPort = port;
            LastHost = host;
            var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            await socket.ConnectAsync(IPAddress.Loopback, localPort, ct);
            return new NetworkStream(socket, true);
        }
    }

    private static async Task<string> Request(int port, string request)
    {
        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, port);
        using var reader = new StreamReader(client.GetStream());
        await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes(request + "\r\n\r\n"));
        return await reader.ReadToEndAsync();
    }

    private static async Task NetworkTests()
    {
        await Test("The desktop port is Discord-only and cannot be enabled for a web-only session", async () =>
        {
            await using var web = new Session(new Scope(false, true, null), Resolver.SystemOnly, 0, new NoDial(), Ready);
            web.Start();
            Reject<InvalidOperationException>(() => web.StartDesktop());
            await using var mixed = new Session(new Scope(true, true, "example.com"), Resolver.Google, 0, new NoDial(), Ready);
            Reject<InvalidOperationException>(() => mixed.StartDesktop());
            mixed.Start();
            int port = mixed.StartDesktop();
            Require(port == mixed.StartDesktop() && port != mixed.Port);
            var pac = await Request(port, $"GET /turna.pac HTTP/1.1\r\nHost: 127.0.0.1:{port}");
            Require(pac.Contains("discord.com") && pac.Contains($"PROXY 127.0.0.1:{port}") &&
                !pac.Contains("example.com") && !pac.Contains("roblox.com"));
            Require((await Request(port, "CONNECT example.com:443 HTTP/1.1")).StartsWith("HTTP/1.1 403"));
            Require((await Request(port, "CONNECT www.roblox.com:443 HTTP/1.1")).StartsWith("HTTP/1.1 403"));
            await mixed.DisposeAsync();
            Reject<ObjectDisposedException>(() => mixed.StartDesktop());
            using var available = new TcpListener(IPAddress.Loopback, port);
            available.Start();
        });
        await Test("A browser request or TCP open cannot report desktop progress without a reply", async () =>
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var dialer = new LocalDialer(((IPEndPoint)server.LocalEndpoint).Port);
            await using var proxy = new Session(new Scope(true, false, null), Resolver.SystemOnly, 0, dialer, Ready);
            proxy.Start();
            int desktop = proxy.StartDesktop();
            foreach (var (port, host) in new[] { (proxy.Port, "updates.discord.com"), (desktop, "updates.discord.com"),
                         (desktop, "gateway.discord.gg") })
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, port);
                var stream = client.GetStream();
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"CONNECT {host}:443 HTTP/1.1\r\n\r\n"));
                using var remote = await server.AcceptTcpClientAsync();
                await stream.ReadExactlyAsync(new byte["HTTP/1.1 200 Connection Established\r\n\r\n"u8.Length]);
                if (host == "updates.discord.com") Require(proxy.Desktop == default);
                else Require(proxy.Desktop.UpdateReplies == 1 && proxy.Desktop.GatewayReplies == 0);
                await remote.GetStream().WriteAsync("abc"u8.ToArray());
                await stream.ReadExactlyAsync(new byte[3]);
                if (port == desktop)
                {
                    for (var i = 0; i < 100 && (host == "updates.discord.com"
                        ? proxy.Desktop.UpdateReplies == 0 : proxy.Desktop.GatewayReplies == 0); i++) await Task.Delay(5);
                    Require(proxy.Desktop.UpdateReplies == 1);
                }
                else Require(proxy.Desktop == default);
            }
            await proxy.DisposeAsync();
            Require(proxy.Desktop == new DesktopTraffic(1, 0, 0, 1, 0, 0));
        });
        await Test("Network refresh preserves an established connection and still relays data both ways", async () =>
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var dialer = new LocalDialer(((IPEndPoint)server.LocalEndpoint).Port);
            await using var proxy = new Session(new Scope(false, false, "example.com"), Resolver.SystemOnly, 0, dialer, Ready);
            proxy.Start();
            using var client = new TcpClient();
            await client.ConnectAsync(IPAddress.Loopback, proxy.Port);
            var local = client.GetStream();
            await local.WriteAsync("CONNECT example.com:443 HTTP/1.1\r\n\r\n"u8.ToArray());
            using var accepted = await server.AcceptTcpClientAsync();
            var remote = accepted.GetStream();
            await local.ReadExactlyAsync(new byte["HTTP/1.1 200 Connection Established\r\n\r\n"u8.Length]);
            await proxy.CheckAsync(refresh: true);
            var bytes = new byte[4];
            await local.WriteAsync("ping"u8.ToArray());
            await remote.ReadExactlyAsync(bytes);
            Require(bytes.AsSpan().SequenceEqual("ping"u8));
            await remote.WriteAsync("pong"u8.ToArray());
            await local.ReadExactlyAsync(bytes);
            Require(bytes.AsSpan().SequenceEqual("pong"u8) && proxy.Traffic.Active == 1);
        });
        await Test("Voice port requires Discord scope, not just an exact host", async () =>
        {
            const string name = "eu.discord.media";
            await using var proxy = new Session(new Scope(false, false, name), Resolver.SystemOnly, 0, new NoDial(), Ready);
            proxy.Start();
            Require((await Request(proxy.Port, $"CONNECT {name}:2048 HTTP/1.1")).StartsWith("HTTP/1.1 403"));
            Require(proxy.Voice == default);
        });
        await Test("Voice signaling routes keep the port, relay bytes and close live counters", async () =>
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var dialer = new LocalDialer(((IPEndPoint)server.LocalEndpoint).Port);
            var ports = new System.Collections.Concurrent.ConcurrentBag<int>();
            await using var proxy = new Session(new Scope(true, false, null), Resolver.SystemOnly, 0, dialer,
                (t, r, ct) => { ports.Add(t.Port); return Ready(t, r, ct); });
            proxy.Start();
            foreach (int port in new[] { 443, 2048 })
            {
                using var client = new TcpClient();
                await client.ConnectAsync(IPAddress.Loopback, proxy.Port);
                var stream = client.GetStream();
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"CONNECT eu.discord.media:{port} HTTP/1.1\r\n\r\n"));
                using var remote = await server.AcceptTcpClientAsync();
                var head = new byte["HTTP/1.1 200 Connection Established\r\n\r\n"u8.Length];
                await stream.ReadExactlyAsync(head);
                Require(head.AsSpan().StartsWith("HTTP/1.1 200 "u8) && dialer.LastPort == port && ports.Contains(port));
                Require(proxy.Voice.Opened == (port == 443 ? 0 : 1));
                await remote.GetStream().WriteAsync("abc"u8.ToArray());
                var bytes = new byte[3];
                await stream.ReadExactlyAsync(bytes);
                for (int i = 0; i < 100 && proxy.Voice.Opened != (port == 443 ? 1 : 2); i++) await Task.Delay(5);
                Require(bytes.AsSpan().SequenceEqual("abc"u8) && proxy.Voice.Active >= 1);
            }
            await proxy.DisposeAsync();
            Require(proxy.Voice == new VoiceTraffic(0, 2, 0));
        });
        var scope = new Scope(false, false, "example.com");
        await Test("PAC limited to loopback origin, selected host and HTTPS/WSS", async () =>
        {
            await using var proxy = new Session(scope, Resolver.Google, 0, new NoDial(), Ready);
            proxy.Start();
            var pac = await Request(proxy.Port, $"GET /turna.pac HTTP/1.1\r\nHost: 127.0.0.1:{proxy.Port}");
            Require(pac.StartsWith("HTTP/1.1 200") && pac.Contains("host==='example.com'")
                && !pac.Contains("discord.com") && pac.Contains("https|wss") && pac.Contains("DIRECT"));
            var bad = await Request(proxy.Port, "GET /turna.pac HTTP/1.1\r\nHost: attacker.example");
            Require(bad.StartsWith("HTTP/1.1 403"));
        });
        await Test("Out-of-scope and oversized requests denied before DNS", async () =>
        {
            await using var proxy = new Session(scope, Resolver.SystemOnly, 0, new NoDial(), Ready);
            proxy.Start();
            var denied = await Request(proxy.Port, "CONNECT evil.example.com:443 HTTP/1.1");
            Require(denied.StartsWith("HTTP/1.1 403"));
            string big = await Request(proxy.Port, new string('X', 8189));
            Require(big.StartsWith("HTTP/1.1 400") && proxy.Traffic.Opened == 0);
        });
        await Test("Port conflicts fail closed and shutdown releases the port", async () =>
        {
            await using var a = new Session(scope, Resolver.SystemOnly, 0);
            a.Start();
            int port = a.Port;
            await using var b = new Session(scope, Resolver.SystemOnly, port);
            Reject<SocketException>(b.Start);
            await a.DisposeAsync();
            await using var c = new Session(scope, Resolver.SystemOnly, port);
            c.Start();
            Require(c.Port == port);
        });
        await Test("Failed route produces HTTP 502 and no upstream stream", async () =>
        {
            await using var proxy = new Session(scope, Resolver.SystemOnly, 0, new NoDial(),
                (_, r, _) => Task.FromResult(new Attempt(r, Outcome.Dns, 2)));
            proxy.Start();
            var response = await Request(proxy.Port, "CONNECT example.com:443 HTTP/1.1");
            Require(response.StartsWith("HTTP/1.1 502") && proxy.Traffic.Failed == 1);
        });
        await Test("Invalid certificate never accepted by TLS check", async () =>
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            var port = ((IPEndPoint)server.LocalEndpoint).Port;
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var request = new CertificateRequest("CN=local.test", key, HashAlgorithmName.SHA256);
            using var temporary = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(1));
            // Schannel needs a certificate with a key handle it can open on Windows.
            using var cert = X509CertificateLoader.LoadPkcs12(temporary.Export(X509ContentType.Pfx), null);
            var probe = new Probes(new LocalDialer(port));
            var attempt = probe.MeasureAsync(new Target(Service.Custom, "example.com", Check: Check.Tls), Route.Direct, default);
            using var tcp = await server.AcceptTcpClientAsync();
            using var ssl = new SslStream(tcp.GetStream());
            try { await ssl.AuthenticateAsServerAsync(cert); }
            catch (Exception e) when (e is AuthenticationException or IOException) { tcp.Close(); }
            var rejected = await attempt;
            if (rejected.Outcome != Outcome.Certificate)
                throw new InvalidOperationException($"Expected certificate rejection, got {rejected}.");
        });
        await Test("CONNECT full duplex, split header, byte counters and stop while connected", async () =>
        {
            using var server = new TcpListener(IPAddress.Loopback, 0);
            server.Start();
            int port = ((IPEndPoint)server.LocalEndpoint).Port;
            await using var proxy = new Session(scope, Resolver.SystemOnly, 0, new LocalDialer(port), Ready);
            proxy.Start();
            using var local = new TcpClient();
            await local.ConnectAsync(IPAddress.Loopback, proxy.Port);
            var stream = local.GetStream();
            await stream.WriteAsync("CONNECT exa"u8.ToArray());
            await stream.WriteAsync("mple.com:443 HTTP/1.1\r\n\r\n"u8.ToArray());
            using var remote = await server.AcceptTcpClientAsync();
            var other = remote.GetStream();
            var head = new byte["HTTP/1.1 200 Connection Established\r\n\r\n"u8.Length];
            await stream.ReadExactlyAsync(head);
            Require(Encoding.ASCII.GetString(head).StartsWith("HTTP/1.1 200"));
            async Task Send(Stream from, Stream to, int seed)
            {
                var data = new byte[256 * 1024];
                new Random(seed).NextBytes(data);
                var received = new byte[data.Length];
                var reading = to.ReadExactlyAsync(received);
                await from.WriteAsync(data);
                await reading;
                Require(data.SequenceEqual(received));
            }
            await Task.WhenAll(Send(stream, other, 1), Send(other, stream, 2));
            Require(proxy.Traffic.Active == 1 && proxy.Traffic.Bytes == 524288);
            await proxy.DisposeAsync();
            Require(proxy.Traffic.Active == 0 && await stream.ReadAsync(new byte[1]) == 0);
        });
    }
}
