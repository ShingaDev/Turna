using System.Text.Json;
using System.Text.Json.Serialization;
using Turna.Core;

if (args.Contains("--voice"))
{
    var result = await VoiceProbe.RunAsync();
    Console.WriteLine($"STUN UDP: {result.Status} {result.Milliseconds:F2} ms");
    if (!result.Reachable) Environment.ExitCode = 1;
    return;
}
if (Array.IndexOf(args, "--compare") is int index && index >= 0)
{
    if (!Enum.TryParse<ComparisonMode>(args.ElementAtOrDefault(index + 1), true, out var mode)
        || !Enum.IsDefined(mode))
    {
        Console.Error.WriteLine("Usage: --compare Turna|GoodbyeDPI|SplitWire");
        Environment.ExitCode = 2;
        return;
    }
    try
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
        await using var session = mode == ComparisonMode.Turna
            ? new Session(new Scope(true, false, null), Resolver.Cloudflare, 0) : null;
        session?.Start();
        var result = await Comparison.RunAsync(mode, session, ct: timeout.Token);
        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions
        {
            WriteIndented = true, Converters = { new JsonStringEnumConverter() }
        }));
    }
    catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
    {
        Console.Error.WriteLine(ex.Message);
        Environment.ExitCode = 1;
    }
    return;
}
if (args.Contains("--benchmark"))
{
    await Benchmark.RunAsync(args.Contains("--turna-only"));
    return;
}
await Suite.RunAsync();
if (args.Contains("--live")) await Live.CheckAsync();
if (args.Contains("--edge")) await BrowserTest.RunAsync();
if (args.Contains("--edge-discord")) await BrowserTest.RunAsync(discord: true);
