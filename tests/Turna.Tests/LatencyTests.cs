using System.Text.Json;
using Turna.Core;

internal static partial class Suite
{
    private sealed class CapturingDialer : IDialer
    {
        public (string Host, int Port, Route Route) Last { get; private set; }
        public ValueTask<Stream> OpenAsync(string host, Route route, CancellationToken ct, int port = 443)
        {
            Last = (host, port, route);
            return ValueTask.FromResult<Stream>(new MemoryStream());
        }
    }

    private static async Task LatencyTests()
    {
        var scope = new Scope(true, false, null);
        const string api = "discord.com";
        const string tls = "stable.dl2.discordapp.net";
        const string voice = "voice-test.discord.media";

        await Test("Lowest TLS median wins, selected route drives one GET and subsequent dials", async () =>
        {
            var network = new CapturingDialer();
            int checks = 0;
            long[] direct = [1, 43, 42], secure = [90, 29, 30];
            int a = 0, b = 0;
            var routes = new Routes(scope, Resolver.Google, network, (target, route, _) =>
            {
                if (target.Check == Check.GatewayApi)
                {
                    checks++;
                    return Task.FromResult(new Attempt(route, Outcome.Ready, 57, 200));
                }
                Require(target.Check == Check.Tls);
                return Task.FromResult(route switch
                {
                    Route.Direct => new Attempt(route, Outcome.Ready, direct[a++]),
                    Route.SecureDns => new Attempt(route, Outcome.Ready, secure[b++]),
                    _ => new Attempt(route, Outcome.Certificate, 4)
                });
            }, default);
            var r = await routes.ResolveAsync(api, default);
            Require(r.Ready && r.Selected.Route == Route.SecureDns && r.Last.Http == 200);
            Require(r.Choices.Single(c => c.Route == Route.SecureDns) == new RouteChoice(Route.SecureDns, 3, 3, 30));
            Require(r.Choices.Single(c => c.Route == Route.Direct).MedianMilliseconds == 42);
            Require(r.Choices.Single(c => c.Route == Route.SystemSplit).MedianMilliseconds == null);
            using var stream = await routes.OpenAsync(api, default);
            Require(network.Last == (api, 443, Route.SecureDns) && a == 3 && b == 3 && checks == 1);
            var json = Report.Export([r], Resolver.Google);
            using var doc = JsonDocument.Parse(json);
            var report = doc.RootElement.GetProperty("targets")[0];
            Require(!json.Contains(api) && report.GetProperty("selected").GetString() == "SecureDns"
                && report.GetProperty("tlsChoices").GetArrayLength() == 6);
        });

        await Test("Reliability beats a faster intermittent route, ties prefer direct and SystemOnly stays local", async () =>
        {
            int recordCalls = 0;
            var routes = new Routes(scope, Resolver.SystemOnly, new NoDial(), (_, route, _) =>
            {
                Require(route is Route.Direct or Route.SystemSplit or Route.SystemRecords);
                if (route == Route.SystemRecords)
                    return Task.FromResult(new Attempt(route, ++recordCalls == 2 ? Outcome.Timeout : Outcome.Ready, 2));
                return Task.FromResult(new Attempt(route, Outcome.Ready, 25));
            }, default);
            var r = await routes.ResolveAsync(tls, default);
            Require(r.Ready && r.Selected.Route == Route.Direct && r.Attempts.Count == 9);
            Require(r.Choices.Single(c => c.Route == Route.SystemRecords).Successes == 2);
        });

        await Test("HTTP and content errors stop validation, transport failures allow next candidate", async () =>
        {
            foreach (var error in new[] { Outcome.HttpStatus, Outcome.UnexpectedContent })
            {
                var validated = new List<Route>();
                var routes = new Routes(scope, Resolver.SystemOnly, new NoDial(), (target, route, _) =>
                {
                    if (target.Check == Check.Tls) return Ready(target, route, default);
                    validated.Add(route);
                    return Task.FromResult(new Attempt(route, route == Route.Direct ? Outcome.Transport : error, 5));
                }, default);
                var r = await routes.ResolveAsync(api, default);
                Require(!r.Ready && r.Selected.Outcome == error);
                Require(validated.SequenceEqual([Route.Direct, Route.SystemRecords]));
            }
        });

        await Test("DNS failures skip variants and slow links get one bounded retry", async () =>
        {
            int seen = 0;
            var routes = new Routes(scope, Resolver.Cloudflare, new NoDial(), (_, route, _) =>
            {
                var outcome = route switch
                {
                    Route.Direct => Outcome.Dns,
                    Route.SecureDns => ++seen == 2 ? Outcome.Ready : Outcome.Timeout,
                    Route.SecureRecords or Route.SecureSplit => Outcome.Tcp,
                    _ => throw new InvalidOperationException("DNS failure was retried")
                };
                return Task.FromResult(new Attempt(route, outcome, 3100));
            }, default);
            var r = await routes.ResolveAsync(tls, default);
            Require(r.Ready && r.Selected.Route == Route.SecureDns && seen == 2 && r.Attempts.Count == 5);
        });

        await Test("No stale TLS success when all contenders fail their last round", async () =>
        {
            var calls = new Dictionary<Route, int>();
            var routes = new Routes(scope, Resolver.SystemOnly, new NoDial(), (_, route, _) =>
            {
                int n = calls[route] = calls.GetValueOrDefault(route) + 1;
                return Task.FromResult(new Attempt(route, n == 3 ? Outcome.Tcp : Outcome.Ready, 2));
            }, default);
            var r = await routes.ResolveAsync(tls, default);
            Require(!r.Ready && !r.Selected.TransportOk);
        });

        await Test("Voice routes use independent host and port keys, custom-only targets keep first success", async () =>
        {
            var network = new CapturingDialer();
            var routes = new Routes(scope, Resolver.SystemOnly, network, (target, route, _) =>
            {
                Require(target.Check == Check.Tls && target.Host == voice);
                var best = target.Port == 2048 ? Route.SystemRecords : Route.Direct;
                return Task.FromResult(new Attempt(route, Outcome.Ready, best == route ? 10 : 25));
            }, default);
            using var stream = await routes.OpenAsync(voice, default, 2048);
            Require(network.Last == (voice, 2048, Route.SystemRecords));
            using var second = await routes.OpenAsync(voice, default);
            Require(network.Last == (voice, 443, Route.Direct));
            var custom = new Routes(new Scope(false, false, voice), Resolver.Google, network, Ready, default);
            Require((await custom.ResolveAsync(voice, default)).Attempts.Count == 1);
        });

        await Test("A cancelled caller leaves the shared comparison running", async () =>
        {
            using var cancel = new CancellationTokenSource();
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            int calls = 0;
            var routes = new Routes(scope, Resolver.SystemOnly, new NoDial(), async (_, route, ct) =>
            {
                Interlocked.Increment(ref calls);
                await release.Task.WaitAsync(ct);
                return new Attempt(route, Outcome.Ready, 20);
            }, default);
            var first = routes.ResolveAsync(tls, cancel.Token);
            var other = routes.ResolveAsync(tls, default);
            cancel.Cancel();
            try { await first; throw new Exception("Cancelled waiter completed"); }
            catch (OperationCanceledException) { }
            release.SetResult();
            Require((await other).Ready && calls == 9);
        });

        await Test("A stalled alternative is timed out without discarding a working route", async () =>
        {
            var routes = new Routes(scope, Resolver.SystemOnly, new NoDial(), async (_, route, ct) =>
            {
                if (route != Route.Direct) await Task.Delay(Timeout.Infinite, ct);
                return new Attempt(route, Outcome.Ready, 25);
            }, default);
            var r = await routes.ResolveAsync(tls, default);
            Require(r.Ready && r.Selected.Route == Route.Direct && r.Attempts.Count(a => a.Outcome == Outcome.Timeout) == 2);
        });
    }
}
