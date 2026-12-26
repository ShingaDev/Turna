using System.Text.Json;

namespace Turna.Core;

// Only built-in targets and explicit UI preferences can reach disk. No arbitrary hostname or history.
public sealed record Preferences(Resolver Dns = Resolver.Cloudflare, bool Discord = true, bool Roblox = false,
    bool RefreshOnChange = true, bool MinimizeToTray = false)
{
    private const int MaxBytes = 4096;
    public static string DefaultPath => Path.Combine(Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData), "Turna", "settings.json");

    private Preferences Normalize() => this with
    {
        Dns = Enum.IsDefined(Dns) ? Dns : Resolver.Cloudflare
    };

    public static Preferences Load(string path)
    {
        try
        {
            using var file = File.OpenRead(path);
            if (file.Length > MaxBytes) return new();
            return JsonSerializer.Deserialize<Preferences>(file)?.Normalize() ?? new();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return new();
        }
    }

    public bool Save(string path)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                JsonSerializer.Serialize(file, Normalize());
                file.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); }
            catch (Exception cleanup) when (cleanup is IOException or UnauthorizedAccessException) { }
            return false;
        }
    }
}
