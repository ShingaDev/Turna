using System.Net;
using Turna.Core;

internal static partial class Suite
{
    private static async Task PerformanceTests()
    {
        Test("Performance test calculates median and nearest-rank p95 from successes only", () =>
        {
            var stats = TransferStats.Summarize([5, null, 1, 2, 20]);
            Require(stats == new TransferStats(4, 5, 3.5, 20));
            Require(TransferStats.Summarize([null, null]) == new TransferStats(0, 2, null, null));
            var sequence = Enumerable.Range(1, 20).Select(i => (double?)i).Reverse().ToArray();
            Require(TransferStats.Summarize(sequence).P95Ms == 19);
        });

        var png = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+yRZsAAAAASUVORK5CYII=");
        Test("Performance test rejects HTML and partial PNG data", () =>
        {
            Require(PerformanceTest.IsPng(png));
            Require(!PerformanceTest.IsPng(png.AsSpan(0, png.Length - 1)));
            Require(!PerformanceTest.IsPng("<html>"u8));
            Require(!PerformanceTest.IsPng(new byte[128]));
        });

        await Test("Performance test excludes warmup and failed samples, separates fresh and pooled clients", async () =>
        {
            int clients = 0, calls = 0;
            HttpClient Factory()
            {
                clients++;
                return new(new AvatarHandler(() => ++calls == 2 ? [] : png));
            }
            var progress = new TransferLog();
            var r = await PerformanceTest.MeasureAsync(Factory, progress, 0, default);
            Require(calls == 25 && clients == 13 && progress.Count == 24);
            Require(r.Fresh.Total == 12 && r.Pooled.Total == 12 && r.Fresh.Successful == 11 && r.Pooled.Successful == 12);
            Require(progress[0].Milliseconds == null && !progress[0].Pooled && progress[1].Pooled);
            Require(progress[^1].Index == progress[^1].Total && progress.Count(x => x.Pooled) == 12);
        });

        await Test("Performance test rejects incomplete warmup and does not label partial runs as completed", async () =>
        {
            int calls = 0;
            var progress = new TransferLog();
            try
            {
                await PerformanceTest.MeasureAsync(() => new(new AvatarHandler(() => { calls++; return []; })), progress, 0, default);
                throw new Exception("Invalid warmup");
            }
            catch (InvalidOperationException) { Require(calls == 1 && progress.Count == 0); }
            using var cancel = new CancellationTokenSource();
            HttpClient Factory() => new(new AvatarHandler(() =>
            {
                if (++calls == 6) cancel.Cancel();
                return png;
            }));
            try
            {
                await PerformanceTest.MeasureAsync(Factory, progress, 0, cancel.Token);
                throw new Exception("Cancellation ignored");
            }
            catch (OperationCanceledException) { Require(progress.Count == 3); }
        });
        await Test("Performance requests require explicitly selected Discord", async () =>
        {
            await using var session = new Session(new Scope(false, true, null), Resolver.Google, 0);
            session.Start();
            try
            {
                await PerformanceTest.RunAsync(session);
                throw new Exception("Non-Discord scope accepted");
            }
            catch (InvalidOperationException) { Require(session.Traffic.Opened == 0); }
        });
    }

    private sealed class TransferLog : List<TransferSample>, IProgress<TransferSample>
    {
        public void Report(TransferSample value) => Add(value);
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
