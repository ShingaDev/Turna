using System.Net;
using Turna.Core;

internal static partial class Suite
{
    private static async Task ComparisonTests()
    {
        Test("Comparison calculates median and nearest-rank p95 from successes only", () =>
        {
            var stats = ComparisonStats.Summarize([5, null, 1, 2, 20]);
            Require(stats == new ComparisonStats(4, 5, 3.5, 20));
            Require(ComparisonStats.Summarize([null, null]) == new ComparisonStats(0, 2, null, null));
            var sequence = Enumerable.Range(1, 20).Select(i => (double?)i).Reverse().ToArray();
            Require(ComparisonStats.Summarize(sequence).P95Ms == 19);
        });

        var quiet = ComparisonEnvironment.Classify(null, 0, false, null, 0);
        var standalone = ComparisonEnvironment.Classify("goodbyedpi", 18, false, null, 0);
        Test("Tool attribution requires a single matching process, service and installation", () =>
        {
            Require(quiet.BlockReason(ComparisonMode.Turna) == null);
            Require(quiet.BlockReason(ComparisonMode.SplitWire) != null);
            Require(quiet.BlockReason(ComparisonMode.GoodbyeDPI) != null);
            Require(standalone.BlockReason(ComparisonMode.Turna) != null);
            Require(standalone.BlockReason(ComparisonMode.GoodbyeDPI) == null);
            var managed = ComparisonEnvironment.Classify("goodbyedpi", 18, true, "goodbyedpi", 18);
            Require(managed.BlockReason(ComparisonMode.SplitWire) == null);
            Require(managed.BlockReason(ComparisonMode.GoodbyeDPI) != null);
            Require(ComparisonEnvironment.Classify("winws2", 7, true, "zapret2", 7).Mode == ComparisonMode.SplitWire);
            Require(ComparisonEnvironment.Classify("winws", 7, false, "zapret", 7).Error != null);
            Require(ComparisonEnvironment.Classify("winws", 7, true, "zapret", 9).Error != null);
            Require(ComparisonEnvironment.Classify("goodbyedpi", 7, true, null, 0).Error != null);
        });

        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+yRZsAAAAASUVORK5CYII=");
        Test("Comparison rejects HTML and partial PNG data", () =>
        {
            Require(Comparison.IsPng(png));
            Require(!Comparison.IsPng(png.AsSpan(0, png.Length - 1)));
            Require(!Comparison.IsPng("<html>"u8));
            Require(!Comparison.IsPng(new byte[128]));
        });

        await Test("Comparison excludes warmup and failed samples, separates fresh and pooled clients", async () =>
        {
            int clients = 0, calls = 0;
            HttpClient Factory()
            {
                clients++;
                return new(new AvatarHandler(() => ++calls == 2 ? [] : png));
            }
            var progress = new ComparisonLog();
            var r = await Comparison.MeasureAsync(ComparisonMode.Turna, Factory, () => quiet, progress, 0, default);
            Require(calls == 25 && clients == 13 && progress.Count == 24);
            Require(r.Fresh.Total == 12 && r.Pooled.Total == 12 && r.Fresh.Successful == 11 && r.Pooled.Successful == 12);
            Require(progress[0].Milliseconds == null && !progress[0].Reuse && progress[1].Reuse);
            Require(progress[^1].Completed == progress[^1].Total && progress.Count(x => x.Reuse) == 12);
        });

        await Test("Comparison rejects mid-run tool changes and respects cancellation", async () =>
        {
            int checks = 0;
            HttpClient Factory() => new(new AvatarHandler(() => png));
            try
            {
                await Comparison.MeasureAsync(ComparisonMode.Turna, Factory,
                    () => ++checks == 1 ? quiet : standalone, null, 0, default);
                throw new Exception("Mixed conditions accepted");
            }
            catch (InvalidOperationException) { Require(checks == 2); }
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            try
            {
                await Comparison.RunAsync(ComparisonMode.GoodbyeDPI, null, ct: cts.Token);
                throw new Exception("Cancellation ignored");
            }
            catch (OperationCanceledException) { }
        });
    }

    private sealed class ComparisonLog : List<ComparisonProgress>, IProgress<ComparisonProgress>
    {
        public void Report(ComparisonProgress value) => Add(value);
    }

    private sealed class AvatarHandler(Func<byte[]> body) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Require(request.RequestUri?.AbsoluteUri == "https://cdn.discordapp.com/embed/avatars/0.png");
            var reply = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body()) };
            reply.Content.Headers.ContentType = new("image/png");
            return Task.FromResult(reply);
        }
    }
}
