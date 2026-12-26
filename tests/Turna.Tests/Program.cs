using System.Text.Json;
using Turna.Core;

if (args.Contains("--voice"))
{
    var result = await VoiceProbe.RunAsync();
    Console.WriteLine($"STUN UDP: {result.Status} {result.Milliseconds:F2} ms");
    if (!result.Reachable) Environment.ExitCode = 1;
    return;
}
if (args.Contains("--quality"))
{
    await using var session = new Session(new Scope(true, false, null), Resolver.Cloudflare, 0);
    session.Start();
    try
    {
        var result = await PerformanceTest.RunAsync(session);
        Console.WriteLine(JsonSerializer.Serialize(result, new JsonSerializerOptions { WriteIndented = true }));
        if (result.Fresh.Successful == 0 || result.Pooled.Successful == 0) Environment.ExitCode = 1;
    }
    catch (Exception ex) when (ex is InvalidOperationException or OperationCanceledException)
    {
        Console.Error.WriteLine(ex.Message);
        Environment.ExitCode = 1;
    }
    return;
}
await Suite.RunAsync();
if (args.Contains("--live")) await Live.CheckAsync();
if (args.Contains("--edge")) await BrowserTest.RunAsync();
if (args.Contains("--edge-discord")) await BrowserTest.RunAsync(discord: true);
