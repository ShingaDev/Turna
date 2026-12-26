using System.Diagnostics;
using System.Net;
using Turna.Core;

internal static class Benchmark
{
    private const string Url = "https://cdn.discordapp.com/embed/avatars/0.png";

    public static async Task RunAsync(bool only)
    {
        const int pairs = 12;
        await using var session = new Session(new Scope(true, false, null), Resolver.Cloudflare, 0);
        session.Start();
        var probes = await session.CheckAsync();
        foreach (var r in probes) Console.WriteLine($"{r.Target.Check} | {r.Last}");
        var cdn = probes.Single(r => r.Target.Check == Check.Avatar);
        if (!cdn.Ready) throw new InvalidOperationException("CDN preflight failed. Skipping latency comparison.");
        if (!cdn.Attempts.Any(a => a.Route == Route.Direct && a.Outcome == Outcome.Ready))
        {
            Console.WriteLine("System path unavailable. Measuring Turna only.");
            only = true;
        }

        HttpClient Build(bool relay) => new(new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseCookies = false, UseProxy = relay,
            Proxy = relay ? new WebProxy($"http://127.0.0.1:{session.Port}") : null
        }) { Timeout = TimeSpan.FromSeconds(9), MaxResponseContentBufferSize = 1024 * 1024 };

        async Task<double> OneAsync(HttpClient client)
        {
            var timer = Stopwatch.StartNew();
            using var result = await client.GetAsync(Url);
            double elapsed = timer.Elapsed.TotalMilliseconds;
            if (result.StatusCode != HttpStatusCode.OK || result.Content.Headers.ContentType?.MediaType != "image/png")
                throw new InvalidOperationException($"Invalid response: {(int)result.StatusCode}. Aborting.");
            return elapsed;
        }

        static double Median(IEnumerable<double> samples)
        {
            var sorted = samples.Order().ToArray();
            return (sorted[(sorted.Length - 1) / 2] + sorted[sorted.Length / 2]) / 2;
        }

        foreach (bool reuse in new[] { false, true })
        {
            using var normal = Build(false);
            using var turna = Build(true);
            if (!only) await OneAsync(normal);
            await OneAsync(turna);
            var a = new List<double>();
            var b = new List<double>();
            for (var i = 0; i < pairs; i++)
            {
                await Task.Delay(850);
                using var freshA = reuse ? null : Build(false);
                using var freshB = reuse ? null : Build(true);
                if (only)
                {
                    b.Add(await OneAsync(freshB ?? turna));
                }
                else if (i % 2 == 0)
                {
                    a.Add(await OneAsync(freshA ?? normal));
                    b.Add(await OneAsync(freshB ?? turna));
                }
                else
                {
                    b.Add(await OneAsync(freshB ?? turna));
                    a.Add(await OneAsync(freshA ?? normal));
                }
            }
            if (only) Console.WriteLine(FormattableString.Invariant($"reuse={reuse} requests={pairs} turna={Median(b):F2}ms"));
            else
            {
                Console.WriteLine(FormattableString.Invariant(
                    $"reuse={reuse} pairs={pairs} system={Median(a):F2}ms turna={Median(b):F2}ms pairedDelta={Median(b.Zip(a, (y,x) => y-x)):F2}ms"));
                Console.WriteLine($"system: {string.Join(", ", a.Select(n => n.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}");
            }
            Console.WriteLine($"turna:  {string.Join(", ", b.Select(n => n.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}");
        }
        Console.WriteLine(session.Traffic);
    }
}
