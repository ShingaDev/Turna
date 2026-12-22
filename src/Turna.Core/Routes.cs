using System.Collections.Concurrent;

namespace Turna.Core;

internal sealed class Routes(Scope scope, Resolver resolver, IDialer dialer,
    Func<Target, Route, CancellationToken, Task<Attempt>> measure, CancellationToken lifetime)
{
    private sealed record Slot(long Expires, Lazy<Task<Result>> Value);
    private readonly ConcurrentDictionary<string, Slot> entries = new(StringComparer.Ordinal);
    private readonly SemaphoreSlim checks = new(8, 8);
    private readonly Dictionary<string, Target> known = scope.Targets.ToDictionary(t => t.Host);

    private async Task<Result> ChooseAsync(Target target)
    {
        await checks.WaitAsync(lifetime).ConfigureAwait(false);
        try
        {
            var attempts = new List<Attempt>();
            Route[] routes = resolver == Resolver.SystemOnly
                ? [Route.Direct, Route.SystemRecords, Route.SystemSplit]
                : [Route.Direct, Route.SecureDns, Route.SecureRecords, Route.SecureSplit,
                    Route.SystemRecords, Route.SystemSplit];
            foreach (var route in routes)
            {
                lifetime.ThrowIfCancellationRequested();
                if ((route is Route.SystemSplit or Route.SystemRecords && attempts[0].Outcome == Outcome.Dns)
                    || (route is Route.SecureSplit or Route.SecureRecords && attempts[^1].Outcome == Outcome.Dns)) continue;
                var attempt = await measure(target, route, lifetime).ConfigureAwait(false);
                attempts.Add(attempt);
                // A valid HTTP error is a server response. Changing routes won't fix a missing page.
                if (attempt.TransportOk) break;
            }
            return new(target, attempts);
        }
        finally { checks.Release(); }
    }

    internal async Task<Result> ResolveAsync(string host, CancellationToken ct)
    {
        if (!scope.Allows(host)) throw new InvalidOperationException("Bu alan adı kapsam dışında.");
        var target = known.GetValueOrDefault(host) ?? new Target(Service.Custom, host, Check: Check.Tls);
        long now = Environment.TickCount64;
        var fresh = new Slot(now + 300_000, new(() => ChooseAsync(target)));
        if (entries.Count > 512)
            foreach (var item in entries.Where(pair => pair.Value.Expires < now))
                entries.TryRemove(item);
        if (entries.Count > 1024 && !entries.ContainsKey(host)) throw new IOException();
        var slot = entries.AddOrUpdate(host, fresh, (_, old) => old.Expires <= now ? fresh : old);
        var result = await slot.Value.Value.WaitAsync(ct).ConfigureAwait(false);
        if (!result.Last.TransportOk && slot.Expires > now + 15_000)
            entries.TryUpdate(host, slot with { Expires = now + 15_000 }, slot);
        return result;
    }

    internal async ValueTask<Stream> OpenAsync(string host, CancellationToken ct)
    {
        var result = await ResolveAsync(host, ct).ConfigureAwait(false);
        if (!result.Last.TransportOk) throw new IOException();
        try { return await dialer.OpenAsync(host, result.Last.Route, ct).ConfigureAwait(false); }
        catch
        {
            entries.TryRemove(host, out _);
            throw;
        }
    }

    internal void Forget(string host) => entries.TryRemove(host, out _);
}
