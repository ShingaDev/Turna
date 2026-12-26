using System.Collections.Concurrent;
using System.Diagnostics;

namespace Turna.Core;

internal sealed class Routes(Scope scope, Resolver resolver, IDialer dialer,
    Func<Target, Route, CancellationToken, Task<Attempt>> measure, CancellationToken lifetime) : IDisposable
{
    // Swapping networks only cancels pending discovery. Established streams use the session token.
    private readonly object network = new();
    private CancellationTokenSource? discovery = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
    private sealed record Slot(long Expires, Lazy<Task<Result>> Value);
    private readonly ConcurrentDictionary<(string Host, int Port), Slot> entries = new();
    private readonly SemaphoreSlim checks = new(8, 8);
    private readonly Dictionary<(string Host, int Port), Target> known =
        scope.Targets.ToDictionary(t => (t.Host, t.Port));

    private async Task<Attempt> ProbeAsync(Target target, Route route, CancellationToken ct, int timeout = 6000)
    {
        await checks.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(timeout);
            var watch = Stopwatch.StartNew();
            try { return await measure(target, route, budget.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (budget.IsCancellationRequested && !ct.IsCancellationRequested)
            {
                return new(route, Outcome.Timeout, watch.ElapsedMilliseconds);
            }
        }
        finally { checks.Release(); }
    }

    // Do not multiply GETs to arbitrary user sites or probe every subresource for speed.
    private async Task<Result> FirstAsync(Target target, CancellationToken ct)
    {
        var attempts = new List<Attempt>();
        Route[] routes = resolver == Resolver.SystemOnly
            ? [Route.Direct, Route.SystemRecords, Route.SystemSplit]
            : [Route.Direct, Route.SecureDns, Route.SecureRecords, Route.SecureSplit,
                Route.SystemRecords, Route.SystemSplit];
        foreach (var route in routes)
        {
            if ((route is Route.SystemSplit or Route.SystemRecords && attempts[0].Outcome == Outcome.Dns)
                || (route is Route.SecureSplit or Route.SecureRecords && attempts[^1].Outcome == Outcome.Dns)) continue;
            var attempt = await ProbeAsync(target, route, ct).ConfigureAwait(false);
            attempts.Add(attempt);
            if (attempt.TransportOk) break;
        }
        return new(target, attempts);
    }

    private static RouteChoice Score(IGrouping<Route, Attempt> group)
    {
        var times = group.Where(a => a.Outcome == Outcome.Ready).Select(a => a.Milliseconds).Order().ToArray();
        int n = times.Length;
        double? median = n == 0 ? null : (times[(n - 1) / 2] + times[n / 2]) / 2.0;
        return new(group.Key, n, group.Count(), median);
    }

    private async Task<Result> CompareAsync(Target target, bool voice, CancellationToken ct)
    {
        // Compare identical, certificate-validated TLS checks. Only the winning route
        // needs a real GET or WebSocket upgrade unless its transport subsequently fails.
        var tls = target with { Check = Check.Tls };
        var attempts = new List<Attempt>();
        int limit = voice ? 1000 : 2500;
        async Task RoundAsync(IEnumerable<Route> routes)
        {
            var batch = await Task.WhenAll(routes.Select(r => ProbeAsync(tls, r, ct, limit))).ConfigureAwait(false);
            attempts.AddRange(batch);
            var best = attempts.Where(a => a.Outcome == Outcome.Ready).Select(a => a.Milliseconds).DefaultIfEmpty(limit).Min();
            limit = (int)Math.Clamp(3 * best, 400, limit);
        }

        // Warm each DNS cache once. No duplicate queries for a failed resolver.
        bool secure = resolver != Resolver.SystemOnly;
        await RoundAsync(secure ? [Route.Direct, Route.SecureDns] : [Route.Direct]).ConfigureAwait(false);
        var variants = new List<Route>();
        if (attempts[0].Outcome != Outcome.Dns) variants.AddRange([Route.SystemRecords, Route.SystemSplit]);
        if (secure && attempts[1].Outcome != Outcome.Dns) variants.AddRange([Route.SecureRecords, Route.SecureSplit]);
        await RoundAsync(variants).ConfigureAwait(false);

        var contenders = attempts.Where(a => a.Outcome == Outcome.Ready).Select(a => a.Route).ToArray();
        if (contenders.Length == 0)
        {
            // The short comparison budget must not lock out a slow but usable link.
            // Give timed-out routes one final chance, in parallel.
            limit = voice ? 2000 : 6000;
            await RoundAsync(attempts.Where(a => a.Outcome == Outcome.Timeout).Select(a => a.Route)).ConfigureAwait(false);
        }
        else if (contenders.Length > 1)
        {
            await RoundAsync(contenders).ConfigureAwait(false);
            await RoundAsync(contenders).ConfigureAwait(false);
        }

        var choices = attempts.GroupBy(a => a.Route).Select(Score).ToArray();
        // All contenders have the same sample count. Disqualify a failed final
        // sample. Stable sorting prefers an unmodified route on exact ties.
        var candidates = choices.Where(c => c.Successes > 0 &&
                attempts.Last(a => a.Route == c.Route).Outcome == Outcome.Ready)
            .OrderByDescending(c => c.Successes).ThenBy(c => c.MedianMilliseconds).ToArray();
        foreach (var candidate in candidates)
        {
            if (target.Check == Check.Tls)
                return new(target, attempts)
                {
                    Choices = choices, Selected = attempts.Last(a => a.Route == candidate.Route)
                };

            var validation = await ProbeAsync(target, candidate.Route, ct).ConfigureAwait(false);
            attempts.Add(validation);
            // An HTTP error is a server response. A different route won't fix it.
            if (validation.TransportOk) break;
        }
        return new(target, attempts) { Choices = choices };
    }

    private Slot FindSlot((string Host, int Port) key, long now, CancellationToken ct)
    {
        if (entries.TryGetValue(key, out var cached) && cached.Expires > now) return cached;
        if (entries.Count > 512)
            foreach (var item in entries.Where(pair => pair.Value.Expires < now))
                entries.TryRemove(item);
        if (entries.Count >= 1024 && !entries.ContainsKey(key)) throw new IOException();
        bool voice = scope.HasDiscord && Scope.IsVoiceHost(key.Host);
        var target = known.GetValueOrDefault(key) ?? new Target(Service.Custom, key.Host, Check: Check.Tls, Port: key.Port);
        var fresh = new Slot(now + 300_000, new(() => voice || target.Service != Service.Custom
            ? CompareAsync(target, voice, ct) : FirstAsync(target, ct)));
        return entries.AddOrUpdate(key, fresh, (_, old) => old.Expires <= now ? fresh : old);
    }

    internal async Task<Result> ResolveAsync(string host, CancellationToken ct, int port = 443)
    {
        if (!scope.Allows(host, port)) throw new InvalidOperationException("Bu alan adı kapsam dışında.");
        ct.ThrowIfCancellationRequested();
        var key = (host, port);
        long now = Environment.TickCount64;
        Slot slot;
        lock (network)
        {
            ObjectDisposedException.ThrowIf(discovery == null, this);
            slot = FindSlot(key, now, discovery.Token);
        }
        var pending = slot.Value.Value;
        Result result;
        try { result = await pending.WaitAsync(ct).ConfigureAwait(false); }
        catch when (pending.IsFaulted || pending.IsCanceled)
        {
            entries.TryRemove(new KeyValuePair<(string, int), Slot>(key, slot));
            throw;
        }
        if (!result.Last.TransportOk && slot.Expires > now + 15_000)
            entries.TryUpdate(key, slot with { Expires = now + 15_000 }, slot);
        return result;
    }

    internal async ValueTask<Stream> OpenAsync(string host, CancellationToken ct, int port = 443)
    {
        var result = await ResolveAsync(host, ct, port).ConfigureAwait(false);
        if (!result.Last.TransportOk) throw new IOException();
        try { return await dialer.OpenAsync(host, result.Selected.Route, ct, port).ConfigureAwait(false); }
        catch when (!ct.IsCancellationRequested)
        {
            Forget(host, port);
            throw;
        }
    }

    internal void ResetNetwork()
    {
        CancellationTokenSource previous;
        lock (network)
        {
            ObjectDisposedException.ThrowIf(discovery == null, this);
            previous = discovery;
            discovery = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
            dialer.ResetNetwork();
            entries.Clear();
        }
        previous.Cancel();
        previous.Dispose();
    }

    public void Dispose()
    {
        CancellationTokenSource? previous;
        lock (network)
        {
            previous = discovery;
            discovery = null;
            entries.Clear();
        }
        previous?.Cancel();
        previous?.Dispose();
    }

    internal void Forget(string host, int port = 443) => entries.TryRemove((host, port), out _);
}
