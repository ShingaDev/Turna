using System.Diagnostics;
using System.Net;

namespace Turna.Core;

public enum ComparisonMode { Turna, GoodbyeDPI, SplitWire }

public sealed record ComparisonProgress(ComparisonMode Mode, int Completed, int Total, bool Reuse, double? Milliseconds);

public sealed record ComparisonStats(int Successful, int Total, double? MedianMs, double? P95Ms)
{
    internal static ComparisonStats Summarize(IReadOnlyList<double?> samples)
    {
        var sorted = samples.OfType<double>().Order().ToArray();
        int n = sorted.Length;
        if (n == 0) return new(0, samples.Count, null, null);
        double median = (sorted[(n - 1) / 2] + sorted[n / 2]) / 2;
        return new(n, samples.Count, median, sorted[(int)Math.Ceiling(.95 * n) - 1]);
    }
}

public sealed record ComparisonResult(ComparisonMode Mode, DateTimeOffset StartedAt,
    ComparisonStats Fresh, ComparisonStats Pooled)
{
    public string Engine { get; init; } = Mode.ToString();
}

public static class Comparison
{
    private const int Pairs = 12;
    private const string Avatar = "https://cdn.discordapp.com/embed/avatars/0.png";
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static Task<string?> BlockReasonAsync(ComparisonMode mode, CancellationToken ct = default)
        => Task.Run(() => ComparisonEnvironment.Read().BlockReason(mode), ct);

    public static async Task<ComparisonResult> RunAsync(ComparisonMode mode, Session? session,
        IProgress<ComparisonProgress>? progress = null, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        if ((mode == ComparisonMode.Turna) != (session != null))
            throw new InvalidOperationException("Yalnızca Turna ölçümünde Discord oturumu açık olmalı.");
        if (!await Gate.WaitAsync(0, ct).ConfigureAwait(false))
            throw new InvalidOperationException("Önce devam eden ölçümü tamamlayın.");
        try
        {
            int? port = session?.Port;
            return await Task.Run(() => MeasureAsync(mode, () => BuildClient(port),
                ComparisonEnvironment.Read, progress, 450, ct), ct).ConfigureAwait(false);
        }
        finally { Gate.Release(); }
    }

    private static HttpClient BuildClient(int? port) => new(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = port.HasValue,
        Proxy = port.HasValue ? new WebProxy($"http://127.0.0.1:{port}") : null,
        MaxResponseHeadersLength = 32
    }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = 1024 * 1024 };

    internal static async Task<ComparisonResult> MeasureAsync(ComparisonMode mode, Func<HttpClient> build,
        Func<ComparisonEnvironment> inspect, IProgress<ComparisonProgress>? progress, int delayMs, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var environment = inspect();
        if (environment.BlockReason(mode) is { } reason)
            throw new InvalidOperationException(reason);
        var startedAt = DateTimeOffset.Now;
        var fresh = new List<double?>(Pairs);
        var pooled = new List<double?>(Pairs);
        using var shared = build();

        // Keep route discovery and the first connection out of the timed samples.
        if (await RequestAsync(shared, 45, ct).ConfigureAwait(false) == null)
            throw new InvalidOperationException("Discord CDN ön kontrolü başarısız. Geçerli PNG alınamadı.");

        void EnsureSameEnvironment()
        {
            ct.ThrowIfCancellationRequested();
            if (inspect() != environment)
                throw new InvalidOperationException("Ölçüm sırasında ağ aracı değişti. Sonuç kaydedilmedi.");
        }

        for (int i = 0; i < Pairs * 2; i++)
        {
            // AB BA AB BA ... reduces order bias. A pooled client may redial after a server close.
            bool reuse = i % 4 is 1 or 2;
            await Task.Delay(delayMs, ct).ConfigureAwait(false);
            EnsureSameEnvironment();
            using var once = reuse ? null : build();
            var ms = await RequestAsync(once ?? shared, 5, ct).ConfigureAwait(false);
            (reuse ? pooled : fresh).Add(ms);
            progress?.Report(new(mode, i + 1, Pairs * 2, reuse, ms));
        }
        EnsureSameEnvironment();
        return new(mode, startedAt, ComparisonStats.Summarize(fresh), ComparisonStats.Summarize(pooled))
            { Engine = environment.Engine };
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
                throw new InvalidOperationException("Discord istek sınırına ulaşıldı. Daha sonra yeniden deneyin.");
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
