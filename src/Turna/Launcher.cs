using System.Diagnostics;
using System.IO;

namespace Turna;

internal static class Launcher
{
    private static readonly string Local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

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
