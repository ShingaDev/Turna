using System.Diagnostics;
using System.Net;

namespace Turna.Core;

public sealed record TransferSample(int Index, int Total, bool Pooled, double? Milliseconds);
public sealed record TransferStats(int Successful, int Total, double? MedianMs, double? P95Ms)
{
    public static TransferStats Summarize(IEnumerable<double?> samples)
    {
        var values = samples.ToArray();
        var sorted = values.OfType<double>().Order().ToArray();
        int n = sorted.Length;
        if (n == 0) return new(0, values.Length, null, null);
        double median = (sorted[(n - 1) / 2] + sorted[n / 2]) / 2;
        return new(n, values.Length, median, sorted[(int)Math.Ceiling(.95 * n) - 1]);
    }
}

public sealed record TransferRun(DateTimeOffset StartedAt, TransferStats Fresh, TransferStats Pooled,
    IReadOnlyList<TransferSample> Samples);

public static class PerformanceTest
{
    private const int Pairs = 12;
    private const string Avatar = "https://cdn.discordapp.com/embed/avatars/0.png";
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<TransferRun> RunAsync(Session session,
        IProgress<TransferSample>? progress = null, CancellationToken ct = default)
    {
        if (!session.IncludesDiscord) throw new InvalidOperationException("Discord hedefini seçip oturumu başlat.");
        if (!await Gate.WaitAsync(0, ct).ConfigureAwait(false))
            throw new InvalidOperationException("Devam eden ölçümü bekle.");
        try
        {
            int port = session.Port;
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct, session.Lifetime);
            budget.CancelAfter(TimeSpan.FromMinutes(2));
            return await MeasureAsync(() => BuildClient(port), progress, 450, budget.Token).ConfigureAwait(false);
        }
        finally { Gate.Release(); }
    }

    private static HttpClient BuildClient(int port) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = true,
        Proxy = new WebProxy($"http://127.0.0.1:{port}"),
        MaxResponseHeadersLength = 32
    }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };

    internal static async Task<TransferRun> MeasureAsync(Func<HttpClient> build, IProgress<TransferSample>? progress,
        int delayMs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var started = DateTimeOffset.Now;
        var samples = new List<TransferSample>(Pairs * 2);
        using var shared = build();
        // Do not charge the first connection or route discovery to an individual sample.
        if (await RequestAsync(shared, 45, ct).ConfigureAwait(false) == null)
            throw new InvalidOperationException("Örnek görsele ulaşılamadı. Bağlantıyı yeniden denetle.");

        for (int i = 0; i < Pairs * 2; i++)
        {
            bool pooled = i % 4 is 1 or 2;
            await Task.Delay(delayMs, ct).ConfigureAwait(false);
            using var fresh = pooled ? null : build();
            var ms = await RequestAsync(fresh ?? shared, 5, ct).ConfigureAwait(false);
            ct.ThrowIfCancellationRequested();
            var sample = new TransferSample(i + 1, Pairs * 2, pooled, ms);
            samples.Add(sample);
            progress?.Report(sample);
        }
        ct.ThrowIfCancellationRequested();
        TransferStats Stats(bool pooled) => TransferStats.Summarize(samples.Where(s => s.Pooled == pooled)
            .Select(s => s.Milliseconds));
        return new(started, Stats(false), Stats(true), samples.AsReadOnly());
    }

    private static async Task<double?> RequestAsync(HttpClient client, int seconds, CancellationToken ct)
    {
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(TimeSpan.FromSeconds(seconds));
        try
        {
            var start = Stopwatch.GetTimestamp();
            using var response = await client.GetAsync(Avatar, HttpCompletionOption.ResponseContentRead, budget.Token)
                .ConfigureAwait(false);
            double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
                throw new InvalidOperationException("İstek sınırına ulaşıldı. Daha sonra yeniden dene.");
            if (response.StatusCode != HttpStatusCode.OK ||
                !string.Equals(response.Content.Headers.ContentType?.MediaType, "image/png", StringComparison.OrdinalIgnoreCase))
                return null;
            byte[] body = await response.Content.ReadAsByteArrayAsync(budget.Token).ConfigureAwait(false);
            return IsPng(body) ? ms : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }

    // Check the PNG signature, 13-byte IHDR, and complete IEND trailer without decoding the image.
    internal static bool IsPng(ReadOnlySpan<byte> body) => body.Length >= 57 &&
        Probes.HasPngHeader(body) &&
        body.EndsWith<byte>([0, 0, 0, 0, 73, 69, 78, 68, 0xAE, 0x42, 0x60, 0x82]);
}
