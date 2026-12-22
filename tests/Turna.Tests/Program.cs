if (args.Contains("--benchmark"))
{
    await Benchmark.RunAsync(args.Contains("--turna-only"));
    return;
}
await Suite.RunAsync();
if (args.Contains("--live")) await Live.CheckAsync();
if (args.Contains("--edge")) await BrowserTest.RunAsync();
if (args.Contains("--edge-discord")) await BrowserTest.RunAsync(discord: true);
