using System.Text.Json;
using Turna.Core;

internal static partial class Suite
{
    private sealed class ResetLog : IDialer
    {
        public int Resets;
        public void ResetNetwork() => Interlocked.Increment(ref Resets);
        public ValueTask<Stream> OpenAsync(string host, Route route, CancellationToken ct, int port = 443)
            => throw new InvalidOperationException("Unexpected network access");
    }

    private static async Task ReliabilityTests()
    {
        Test("Preferences retain only built-in targets and user settings, including no targets", () =>
        {
            var temp = Directory.CreateTempSubdirectory("TurnaPreferences-");
            try
            {
                var path = Path.Combine(temp.FullName, "settings.json");
                Require(Preferences.Load(path) == new Preferences());
                var choice = new Preferences(Resolver.Google, false, true, false, true);
                Require(choice.Save(path) && Preferences.Load(path) == choice);
                var empty = choice with { Roblox = false };
                Require(empty.Save(path) && Preferences.Load(path) == empty);
                using var json = JsonDocument.Parse(File.ReadAllBytes(path));
                Require(json.RootElement.EnumerateObject().Select(p => p.Name).Order().SequenceEqual(
                    new[] { "Discord", "Dns", "MinimizeToTray", "RefreshOnChange", "Roblox" }.Order()));
                Require(temp.GetFiles().Length == 1);
            }
            finally { temp.Delete(true); }
        });

        Test("Truncated, oversized, unknown or unwritable settings do not block startup", () =>
        {
            var temp = Directory.CreateTempSubdirectory("TurnaSettings-");
            try
            {
                string path = Path.Combine(temp.FullName, "settings.json");
                foreach (var data in new[] { "{", "null", "[]", "{\"Dns\":42}", "{\"Dns\":1}" + new string(' ', 4097) })
                {
                    File.WriteAllText(path, data);
                    Require(Preferences.Load(path) == new Preferences());
                }
                Require(!new Preferences().Save(Path.Combine(path, "settings.json")));
                Require(!new Preferences().Save(temp.FullName) && temp.GetFiles().Length == 1);
            }
            finally { temp.Delete(true); }
        });

        Test("Diagnosis is actionable and never repeats private hostnames or response details", () =>
        {
            string Suggest(Outcome outcome, int? http = null) => Diagnosis.Suggest(
                new Result(Target.Custom("private.example.com"), [new(Route.Direct, outcome, 5, http)]));
            foreach (var outcome in Enum.GetValues<Outcome>())
            {
                var text = Suggest(outcome);
                Require((text.Length == 0) == (outcome == Outcome.Ready));
                Require(!text.Contains("private.example.com"));
            }
            Require(Suggest(Outcome.HttpStatus, 429) != Suggest(Outcome.HttpStatus, 503));
            Require(Suggest(Outcome.Certificate).Contains("Sertifika"));
        });

        Test("A desktop launch waits for the updater before suggesting a repair", () =>
        {
            var baseline = new DesktopTraffic(3, 2, 4, 1, 0, 1);
            var starting = DesktopProgress.Observe(baseline, baseline, 4, false);
            Require(starting.Stage == DesktopStage.Starting && !starting.OfferRepair);
            Require(DesktopProgress.Observe(baseline, baseline, 17, true).Stage == DesktopStage.Starting);
            var stalled = DesktopProgress.Observe(baseline, baseline, 18, true);
            Require(stalled.Stage == DesktopStage.WaitingForUpdate && stalled.OfferRepair);
            var exited = DesktopProgress.Observe(baseline, baseline, 5, false);
            Require(exited.Stage == DesktopStage.Closed && exited.OfferRepair);
        });

        Test("An update can be skipped, a closed gateway never suggests update repair", () =>
        {
            DesktopProgress Observe(DesktopTraffic observed) => DesktopProgress.Observe(default, observed, 40, true);
            Require(Observe(new(1, 0, 0, 0, 0, 0)).Stage == DesktopStage.Updating);
            Require(Observe(new(1, 1, 0, 0, 0, 0)).Stage == DesktopStage.Downloading);
            var app = Observe(new(0, 0, 1, 0, 0, 0));
            Require(app.Stage == DesktopStage.App && !app.OfferRepair);
            var gateway = Observe(new(0, 0, 1, 1, 1, 0));
            Require(gateway.Stage == DesktopStage.Gateway && gateway.Gateway && !gateway.OfferRepair);
            var reconnecting = Observe(new(0, 0, 1, 1, 0, 1));
            Require(reconnecting.Stage == DesktopStage.Reconnecting && !reconnecting.Gateway && !reconnecting.OfferRepair);
        });

        await Test("Network refresh resets DNS, the built-in cache and on-demand routes together", async () =>
        {
            var log = new ResetLog();
            int calls = 0;
            var routes = new Routes(new Scope(true, false, null), Resolver.Google, log, (target, route, ct) =>
            {
                Interlocked.Increment(ref calls);
                return Ready(target, route, ct);
            }, default);
            async Task Run()
            {
                await routes.ResolveAsync("cdn.discordapp.com", default);
                await routes.ResolveAsync("images.discordapp.net", default);
                await routes.ResolveAsync("eu.discord.media", default, 2048);
            }
            await Run();
            int start = calls;
            await Run();
            Require(start > 0 && start == calls && log.Resets == 0);
            routes.ResetNetwork();
            await Run();
            Require(calls == 2 * start && log.Resets == 1);
        });

        await Test("Changing networks cancels queued discovery without ending the session", async () =>
        {
            var log = new ResetLog();
            var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            await using var session = new Session(new Scope(false, false, "example.com"), Resolver.SystemOnly, 0,
                log, async (_, route, ct) =>
                {
                    if (log.Resets == 0)
                    {
                        start.TrySetResult();
                        await Task.Delay(Timeout.Infinite, ct);
                    }
                    return new Attempt(route, Outcome.Ready, 5);
                });
            session.Start();
            int port = session.Port;
            var old = session.CheckAsync();
            await start.Task;
            session.InvalidateNetwork();
            try { await old; throw new Exception("Old network probe continued"); }
            catch (OperationCanceledException) { }
            Require(!session.Lifetime.IsCancellationRequested && session.Port == port);
            Require((await session.CheckAsync()).Single().Ready && log.Resets == 1);
        });

        await Test("A delayed response from the old network cannot displace the refreshed route", async () =>
        {
            var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var log = new ResetLog();
            int calls = 0;
            await using var session = new Session(new Scope(false, false, "example.com"), Resolver.SystemOnly, 0,
                log, async (_, route, ct) =>
                {
                    int index = Interlocked.Increment(ref calls);
                    if (index == 1) await gate.Task; // Simulate a resolver that ignores cancellation.
                    return new Attempt(route, Outcome.Ready, index);
                });
            var first = session.CheckAsync();
            Require(!first.IsCompleted);
            var next = await session.CheckAsync(refresh: true);
            gate.SetResult();
            Require((await first).Single().Last.Milliseconds == 1);
            Require((await session.CheckAsync()).Single().Last.Milliseconds == 2);
            Require(next.Single().Last.Milliseconds == 2 && calls == 2 && log.Resets == 1);
        });
    }
}
