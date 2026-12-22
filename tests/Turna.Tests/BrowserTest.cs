using System.Diagnostics;
using Turna.Core;

internal static class BrowserTest
{
    public static async Task RunAsync(bool discord = false)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        var edge = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            @"Microsoft\Edge\Application\msedge.exe");
        var scratch = Directory.CreateTempSubdirectory("Turna-Edge-");
        var scope = discord ? new Scope(true, false, null) : new Scope(false, false, "example.com");
        var target = discord ? "https://discord.com/api/v10/gateway" : "https://example.com/";
        var expected = discord ? "gateway.discord.gg" : "Example Domain";
        await using var session = new Session(scope, Resolver.Cloudflare, 0);
        session.Start();
        var options = new ProcessStartInfo(edge)
        {
            UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true,
            CreateNoWindow = true,
            ArgumentList =
            {
                "--headless=new", "--dump-dom", "--no-first-run", "--no-default-browser-check",
                "--disable-background-networking", "--user-data-dir=" + scratch.FullName,
                "--proxy-pac-url=" + session.PacUrl, target
            }
        };
        using var proc = Process.Start(options)!;
        var html = proc.StandardOutput.ReadToEndAsync();
        var errors = proc.StandardError.ReadToEndAsync();
        try
        {
            await proc.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(35));
            await errors;
            if (proc.ExitCode != 0 || !(await html).Contains(expected) || session.Traffic.Opened == 0)
                throw new InvalidOperationException($"Edge PAC failed: {proc.ExitCode}, {session.Traffic}");
            Console.WriteLine($"PASS: Edge loaded {target} via PAC. {session.Traffic}");
        }
        finally
        {
            if (!proc.HasExited) proc.Kill(entireProcessTree: true);
            if (scratch.Parent?.FullName == Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()))
                && scratch.Name.StartsWith("Turna-Edge-", StringComparison.Ordinal))
            {
                try { scratch.Delete(recursive: true); }
                catch (IOException) { /* Edge may still be releasing profile files. */ }
            }
        }
    }
}
