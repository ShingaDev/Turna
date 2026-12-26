using System.Net;
using System.Text;
using System.Text.Json;
using Turna.Core;

internal static partial class Suite
{
    private static int passed;
    private static void Require(bool pass)
    {
        if (!pass) throw new InvalidOperationException("Assertion failed");
    }

    private static void Test(string title, Action test)
    {
        test();
        Console.WriteLine($"ok {++passed,2}  {title}");
    }

    private static async Task Test(string title, Func<Task> test)
    {
        await test().WaitAsync(TimeSpan.FromSeconds(12));
        Console.WriteLine($"ok {++passed,2}  {title}");
    }

    private static void Reject<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}");
    }

    private static Task<Attempt> Ready(Target target, Route route, CancellationToken ct)
        => Task.FromResult(new Attempt(route, Outcome.Ready, 3));

    public static async Task RunAsync()
    {
        Test("IDN, case and final dot", () =>
        {
            Require(Domains.Normalize("ÖRNEK.com.") == "xn--rnek-4qa.com");
            Require(Domains.Normalize("  DisCord.com  ") == "discord.com");
        });
        Test("URL, credentials, script injection, local names and IP rejected", () =>
        {
            foreach (string value in new[] { " localhost", "localhost.", "x.local", "10.0.0.1",
                "http://example.com", "e.com:80", "a..b", "a.com..", "a.com/?q=1", "x.localhost",
                "a.evil');return'DIRECT';//", "a@b.com", "a.com\nx", "127.1", "a.b%00", "192.168.0.1." })
                Reject<FormatException>(() => Domains.Normalize(value));
        });
        Test("No empty scope or duplicate probe", () =>
        {
            Reject<ArgumentException>(() => new Scope(false, false, null));
            Require(new Scope(true, false, "Discord.com").Targets.Count == 5);
            Require(new Scope(true, true, "help.discord.com").Targets.Count == 7);
        });
        Test("Suffix boundary and exact custom domain", () =>
        {
            var scope = new Scope(true, false, "one.example.com");
            Require(scope.Allows("cdn.discordapp.com") && scope.Allows("one.example.com"));
            foreach (string host in new[] { "discord.com.evil.net", "notdiscord.com", "example.com",
                "a.one.example.com", "roblox.com", "discordnet.com" })
                Require(!scope.Allows(host));
        });
        Test("Loopback, private, multicast, mapped addresses and documentation blocks", () =>
        {
            foreach (string ip in new[] { "0.0.0.0", "127.0.0.2", "100.64.1.2", "10.1.1.1",
                "172.17.3.2", "169.254.169.254", "192.168.1.1", "198.19.0.1", "192.0.2.1",
                "240.0.0.1", "224.0.0.1", "255.255.255.255", "::", "::1", "fe80::1",
                "::ffff:10.0.0.1", "fd00::1", "2001:db8::1", "2002:7f00:1::1", "64:ff9b::a00:1" })
                Require(!Domains.IsPublic(IPAddress.Parse(ip)));
            Require(Domains.IsPublic(IPAddress.Parse("1.1.1.1")));
            Require(Domains.IsPublic(IPAddress.Parse("2606:4700:4700::1111")));
        });
        Test("DoH filters address families, CNAME, local answers and negative replies", () =>
        {
            var data = """{"Status":0,"Answer":[{"type":5,"data":"x.net"},{"type":1,"data":"127.0.0.1"},{"type":1,"data":"8.8.8.8","TTL":21},{"type":28,"data":"2606:4700:4700::1111"}]}"""u8.ToArray();
            var records = Dialer.ParseResponse(data, 1);
            Require(records.Length == 1 && records[0].Time == 21);
            Require(records[0].Address.Equals(IPAddress.Parse("8.8.8.8")));
            Require(Dialer.ParseResponse(data, 28).Length == 1);
            Require(Dialer.ParseResponse("""{"Status":3}"""u8.ToArray(), 1).Length == 0);
        });
        Test("CONNECT limited to 443 plus Discord voice on 2048", () =>
        {
            Require(Session.Destination("CONNECT Example.com:443 HTTP/1.1") == ("example.com", 443));
            Require(Session.Destination("CONNECT Eu.Discord.Media:2048 HTTP/1.1") == ("eu.discord.media", 2048));
            foreach (var bad in new[] { "example.com", "discord.media", "notdiscord.media", "x.discord.media.example.org" })
                Require(Session.Destination($"CONNECT {bad}:2048 HTTP/1.1") == null);
            foreach (string value in new[] { "GET / HTTP/1.1", "CONNECT x.com:22 HTTP/1.1",
                "CONNECT 127.0.0.1:443 HTTP/1.1", "CONNECT x.com:443 HTTP/2",
                "CONNECT x.com@evil.com:443 HTTP/1.1", "CONNECT x.com:443#s HTTP/1.1",
                "CONNECT x.com:443:443 HTTP/1.1", "CONNECT  x.com:443 HTTP/1.1" })
                Require(Session.Destination(value) == null);
        });
        await Test("Update check requires the Windows manifest, no install id and no download", async () =>
        {
            var target = Target.Discord.Single(t => t.Check == Check.Manifest);
            Require(!target.Path.Contains("install_id") && target.Host == "updates.discord.com");
            const string valid = """{"full":{"host_version":[1,0,9250],"url":"https://stable.dl2.discordapp.net/distro/app/stable/win/x64/1.0.9250/full.distro"}}""";
            static Task<bool> CheckBody(string text) =>
                Probes.IsManifestAsync(new MemoryStream(Encoding.UTF8.GetBytes(text)), default);
            Require(await CheckBody(valid));
            foreach (var invalid in new[] { "[]", "{}", valid.Replace("https:", "http:"),
                valid.Replace("app.net/", "app.net.example.com/"), valid.Replace("win/x64", "linux/x64"),
                valid.Replace("1,0", "true,null"), valid + new string(' ', 65536) })
                Require(!await CheckBody(invalid));
        });
        await Test("Gateway content must be a bounded Discord response", async () =>
        {
            foreach (string value in new[] { "<html>OK</html>", """{"url":"wss://example.com/"}""",
                """{"url":"wss://gateway.discord.gg.evil.net"}""", "[]", new string('x', 5000) })
                Require(!await Probes.IsGatewayAsync(new MemoryStream(Encoding.UTF8.GetBytes(value)), default));
            Require(await Probes.IsGatewayAsync(new MemoryStream("""{"url":"wss://gateway.discord.gg/"}"""u8.ToArray()), default));
        });
        await Test("Two writes preserve every byte, following writes pass through", async () =>
        {
            var data = new byte[] { 22, 3, 1, 0, 16 }.Concat("www.example.com"u8.ToArray()).ToArray();
            using var sink = new WriteLog();
            using var split = new OpeningStream(sink, "example.com");
            await split.WriteAsync(data);
            await split.WriteAsync(data);
            Require(sink.ToArray().SequenceEqual(data.Concat(data)));
            Require(sink.Sizes.Count == 3 && sink.Sizes[0] == 14 && sink.Sizes[^1] == data.Length);
            Require(OpeningStream.Cut("text"u8, "example.com") == 0);
            Require(OpeningStream.Cut(data, "absent.com") == 2);
        });
        Test("Export omits custom hostname and all private input", () =>
        {
            var r = new Result(Target.Custom("private.example.net"),
                [new(Route.SecureDns, Outcome.Ready, 42, 200)]);
            string json = Report.Export([r], Resolver.Google);
            Require(!json.Contains("private.example.net") && !json.Contains("127.0.0.1"));
            using var doc = JsonDocument.Parse(json);
            Require(doc.RootElement.GetProperty("targets")[0].GetProperty("Ready").GetBoolean());
        });
        await Test("TLS record boundaries preserve the entire handshake and subsequent records", async () =>
        {
            var first = new byte[] { 22, 3, 1, 0, 19, 1, 0, 0, 15 }.Concat("www.example.com"u8.ToArray()).ToArray();
            byte[] next = [23, 3, 3, 0, 2, 3, 4];
            var combined = first.Concat(next).ToArray();
            var framed = OpeningStream.Reframe(combined, "example.com")!;
            Require(framed.Length == combined.Length + 5);
            int cut = framed[4];
            Require(framed[5 + cut] == 22 && framed[9 + cut] + cut == 19);
            Require(framed[5..(5 + cut)].Concat(framed[(10 + cut)..]).SequenceEqual(combined[5..]));
            Require(OpeningStream.Reframe(next, "example.com") == null);
            using var sink = new MemoryStream();
            using var open = new OpeningStream(sink, "example.com", records: true);
            foreach (var b in first) await open.WriteAsync(new byte[] { b });
            await open.WriteAsync(next);
            Require(sink.ToArray().SequenceEqual(framed));
        });
        Test("Short, invalid or non-ClientHello records stay untouched", () =>
        {
            byte[][] inputs = [[], [22, 3], [22, 3, 1, 0, 9, 1, 0, 0, 4, 42],
                [22, 3, 3, 0, 5, 2, 0, 0, 1, 4], [23, 3, 3, 0, 5, 1, 0, 0, 1, 4]];
            foreach (var input in inputs) Require(OpeningStream.Reframe(input, "example.com") == null);
        });
        await RouteTests();
        Test("Prefer Discord's install-state launcher, fall back to the newest versioned app", () =>
        {
            var temp = Directory.CreateTempSubdirectory("Turna-launch-");
            try
            {
                Require(DiscordDesktop.FindClient(temp.FullName) == null);
                foreach (string folder in new[] { "app-1.0.9", "app-1.0.10", "app-bad", "phoenix-2.0.1" })
                    File.WriteAllText(Path.Combine(temp.CreateSubdirectory(folder).FullName, "Discord.exe"), "");
                string app = Path.Combine(temp.FullName, "Discord.exe");
                Require(DiscordDesktop.FindClient(temp.FullName) == Path.Combine(temp.FullName, "app-1.0.10", "Discord.exe"));
                File.WriteAllText(app, "");
                Require(DiscordDesktop.FindClient(temp.FullName) == app);
                string? env = Environment.GetEnvironmentVariable("HTTPS_PROXY");
                var info = DiscordDesktop.CreateStartInfo(app, 5555);
                Require(info.Environment["HTTPS_PROXY"] == "http://127.0.0.1:5555" &&
                    info.ArgumentList.Single() == "--proxy-pac-url=http://127.0.0.1:5555/turna.pac" &&
                    !info.UseShellExecute && Environment.GetEnvironmentVariable("HTTPS_PROXY") == env);
            }
            finally { temp.Delete(true); }
        });
        await NetworkTests();
        await UpdateTests();
        await VoiceProbeTests();
        await LatencyTests();
        await PerformanceTests();
        await ReliabilityTests();
        Console.WriteLine($"PASS: {passed} offline tests");
    }

    private sealed class WriteLog : MemoryStream
    {
        public readonly List<int> Sizes = [];
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
        {
            Sizes.Add(buffer.Length);
            return base.WriteAsync(buffer, ct);
        }
    }

    private sealed class NoDial : IDialer
    {
        public ValueTask<Stream> OpenAsync(string host, Route route, CancellationToken ct, int port = 443)
            => throw new InvalidOperationException("Unexpected network access");
    }

    private static async Task RouteTests()
    {
        var scope = new Scope(false, false, "example.com");
        async Task<Result> Simulate(Resolver resolver, params Outcome[] steps)
        {
            var queue = new Queue<Outcome>(steps);
            var routes = new Routes(scope, resolver, new NoDial(),
                (_, route, _) => Task.FromResult(new Attempt(route, queue.Dequeue(), 2)), default);
            return await routes.ResolveAsync("example.com", default);
        }
        await Test("Direct success never contacts a second resolver", async () =>
            Require((await Simulate(Resolver.Google, Outcome.Ready)).Attempts.Count == 1));
        await Test("DNS failure skips duplicate lookup and advances to the working route", async () =>
        {
            var r = await Simulate(Resolver.Cloudflare, Outcome.Dns, Outcome.Tcp, Outcome.Ready);
            Require(r.Last.Route == Route.SecureRecords && r.Ready);
            r = await Simulate(Resolver.Cloudflare, Outcome.Dns, Outcome.Dns);
            Require(r.Attempts.Count == 2 && !r.Ready);
        });
        await Test("System-only never uses DoH", async () =>
        {
            var r = await Simulate(Resolver.SystemOnly, Outcome.Timeout, Outcome.Ready);
            Require(r.Last.Route == Route.SystemRecords && r.Attempts.Count == 2);
        });
        await Test("Unexpected HTTP status or content cannot turn green", async () =>
        {
            foreach (var error in new[] { Outcome.HttpStatus, Outcome.UnexpectedContent })
            {
                var r = await Simulate(Resolver.Google, error);
                Require(!r.Ready && r.Last.TransportOk && r.Attempts.Count == 1);
            }
        });
        await Test("A failed service does not veto another", async () =>
        {
            await using var session = new Session(new Scope(true, true, null), Resolver.SystemOnly, 0, new NoDial(),
                (target, route, ct) => target.Service == Service.Discord ? Ready(target, route, ct)
                    : Task.FromResult(new Attempt(route, Outcome.Timeout, 100)));
            var all = await session.CheckAsync();
            Require(all.Count(r => r.Ready) == 5 && !all.Last().Ready);
        });
        await Test("32 concurrent callers share one check, refresh invalidates it", async () =>
        {
            int n = 0;
            await using var session = new Session(scope, Resolver.Cloudflare, 0, new NoDial(), async (_, route, ct) =>
            {
                Interlocked.Increment(ref n);
                await Task.Delay(30, ct);
                return new Attempt(route, Outcome.Ready, 30);
            });
            await Task.WhenAll(Enumerable.Range(0, 32).Select(_ => session.CheckAsync()));
            Require(n == 1);
            await session.CheckAsync(refresh: true);
            Require(n == 2);
        });
        await Test("Cancellation interrupts a pending check", async () =>
        {
            await using var session = new Session(scope, Resolver.Cloudflare, 0, new NoDial(), async (_, route, ct) =>
            {
                await Task.Delay(Timeout.Infinite, ct);
                return new Attempt(route, Outcome.Ready, 1);
            });
            var pending = session.CheckAsync();
            await session.DisposeAsync();
            try { await pending; throw new Exception("Check completed after cancellation"); }
            catch (OperationCanceledException) { }
        });
    }
}
