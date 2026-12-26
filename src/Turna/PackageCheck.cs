using System.Net.Http;
using Turna.Core;

namespace Turna;

// Runs inside the distributed executable. No public network, application launch or hosts changes.
internal static class PackageCheck
{
    internal static async Task<int> RunAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var window = new MainWindow(null);
        try
        {
            window.FrameRoot.Measure(new System.Windows.Size(1060, 746));
            if (window.HomeNav.Tag as string != "Current" || !window.QuickLaunch.IsEnabled ||
                window.RepairButton.IsEnabled || window.BuildNumber.Text.Length < 2) return 2;

            await using var session = new Session(new Scope(true, true, null), Resolver.SystemOnly, 0);
            session.Start();
            int desktop = session.StartDesktop();
            using var http = new HttpClient(new SocketsHttpHandler
            {
                UseProxy = false, UseCookies = false, AllowAutoRedirect = false
            });
            var webPac = await http.GetStringAsync(session.PacUrl, timeout.Token);
            var appPac = await http.GetStringAsync($"http://127.0.0.1:{desktop}/turna.pac", timeout.Token);
            if (!webPac.Contains("roblox.com") || !appPac.Contains("discord.com") || appPac.Contains("roblox.com") ||
                !appPac.Contains($"PROXY 127.0.0.1:{desktop}") || session.Traffic != default) return 3;

            await UpdateHelper.RunAsync(null, timeout.Token, dryRun: true);
            timeout.Token.ThrowIfCancellationRequested();
            return 0;
        }
        finally { window.Close(); }
    }
}
