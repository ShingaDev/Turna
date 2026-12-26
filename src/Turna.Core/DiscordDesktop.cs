using System.Diagnostics;

namespace Turna.Core;

public static class DiscordDesktop
{
    public static bool IsRunning()
    {
        var running = Process.GetProcessesByName("Discord");
        foreach (var process in running) process.Dispose();
        return running.Length > 0;
    }

    public static void Launch(Session session)
    {
        if (IsRunning())
            throw new InvalidOperationException("Discord zaten açık. Sistem tepsisinden tamamen çıkıp yeniden dene.");
        string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Discord");
        string? app = FindClient(root);
        if (app == null)
            throw new InvalidOperationException("Discord’un standart Windows kurulumu bulunamadı. Web’i açabilirsin.");
        var info = CreateStartInfo(app, session.StartDesktop());
        using var process = Process.Start(info) ?? throw new InvalidOperationException("Discord başlatılamadı.");
    }

    internal static string? FindClient(string root)
    {
        // The launcher at the install root reads Discord's own install-state.
        // Older Squirrel layouts can have only versioned directories.
        string launcher = Path.Combine(root, "Discord.exe");
        if (File.Exists(launcher)) return launcher;
        if (!Directory.Exists(root)) return null;
        return Directory.EnumerateDirectories(root, "app-*")
            .Select(dir => (File: Path.Combine(dir, "Discord.exe"),
                Version: Version.TryParse(Path.GetFileName(dir)[4..], out var v) ? v : null))
            .Where(item => item.Version != null && File.Exists(item.File))
            .OrderByDescending(item => item.Version)
            .Select(item => item.File).FirstOrDefault();
    }

    internal static ProcessStartInfo CreateStartInfo(string app, int port)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(port, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(port, 65535);
        string local = $"http://127.0.0.1:{port}";
        var info = new ProcessStartInfo(app)
        {
            WorkingDirectory = Path.GetDirectoryName(app)!,
            UseShellExecute = false,
            ArgumentList = { "--proxy-pac-url=" + local + "/turna.pac" }
        };
        // The native updater is separate from Chromium. Change only the new process tree.
        info.Environment["HTTPS_PROXY"] = local;
        info.Environment["NO_PROXY"] = "localhost,127.0.0.1,::1";
        return info;
    }
}
