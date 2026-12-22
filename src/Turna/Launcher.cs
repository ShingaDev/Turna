using System.Diagnostics;
using System.IO;

namespace Turna;

internal static class Launcher
{
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    public static void Discord(int port)
    {
        var open = Process.GetProcessesByName("Discord");
        foreach (var item in open) item.Dispose();
        if (open.Length > 0)
            throw new InvalidOperationException("Discord açık. Sistem tepsisinden Discord’u kapatıp tekrar dene veya Web’i aç.");

        var root = Path.Combine(Local, "Discord");
        if (Directory.Exists(root))
        {
            var app = Directory.EnumerateDirectories(root, "app-*")
                .Select(dir => (File: Path.Combine(dir, "Discord.exe"),
                    Version: Version.TryParse(Path.GetFileName(dir)[4..], out var v) ? v : null))
                .Where(item => item.Version != null && File.Exists(item.File))
                .OrderByDescending(item => item.Version)
                .Select(item => item.File).FirstOrDefault();
            if (app != null)
            {
                Start(app, $"--proxy-server=http://127.0.0.1:{port}");
                return;
            }
        }
        throw new InvalidOperationException("Discord’un standart Windows kurulumu bulunamadı. Web düğmesini kullanabilirsin.");
    }

    public static void Browser(string pacUrl, string url)
    {
        string[] bases =
        [
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Local
        ];
        string[] paths = [@"Microsoft\Edge\Application\msedge.exe", @"Google\Chrome\Application\chrome.exe"];
        var browser = paths.SelectMany(path => bases.Where(Path.IsPathRooted).Select(folder => Path.Combine(folder, path)))
            .FirstOrDefault(File.Exists) ?? throw new InvalidOperationException(
                "Edge veya Chrome bulunamadı. Ayarlar bölümündeki PAC adresini destekleyen bir tarayıcı kullan.");
        Start(browser, "--user-data-dir=" + Path.Combine(Local, "Turna", "Browser"),
            "--no-first-run", "--no-default-browser-check", "--proxy-pac-url=" + pacUrl, "--new-window", url);
    }

    private static void Start(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file)
        {
            WorkingDirectory = Path.GetDirectoryName(file)!, UseShellExecute = false
        };
        foreach (var arg in args) info.ArgumentList.Add(arg);
        using var process = Process.Start(info);
    }
}
