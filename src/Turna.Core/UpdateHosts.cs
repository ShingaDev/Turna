using System.Text;

namespace Turna.Core;

// The file path and mapping are constants, never supplied by the unprivileged process.
// Work on bytes so BOM, non-ASCII comments, newlines, and independent changes survive.
public static class UpdateHosts
{
    private const string Line = Session.UpdateBridge.Address + " " + Session.UpdateBridge.Host + " # Turna temporary update";
    private static readonly byte[] Marker = Encoding.ASCII.GetBytes("\r\n" + Line + "\r\n");
    private const int Limit = 4 * 1024 * 1024;

    private static FileStream Open()
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException();
        string folder = Path.Combine(Environment.SystemDirectory, "drivers", "etc");
        string file = Path.Combine(folder, "hosts");
        if ((File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Beklenmeyen hosts yolu.");
        return new FileStream(file, FileMode.Open, FileAccess.ReadWrite, FileShare.Read);
    }

    private static byte[] Snapshot(Stream file)
    {
        if (file.Length > Limit + Marker.Length) throw new IOException("hosts dosyası çok büyük.");
        file.Position = 0;
        var data = new byte[(int)file.Length];
        file.ReadExactly(data);
        if (data.Contains((byte)0)) throw new IOException("hosts biçimi desteklenmiyor.");
        return data;
    }

    internal static void Add(Stream file)
    {
        var before = Snapshot(file);
        if (before.Length > Limit) throw new IOException();
        var text = Encoding.UTF8.GetString(before).TrimStart('\uFEFF');
        if (text.Contains("Turna temporary update", StringComparison.Ordinal))
            throw new InvalidOperationException("Önce eski geçici kaydı temizle.");
        var lines = text.Split(['\r', '\n']);
        foreach (var line in lines)
        {
            var labels = line.Split('#', 2)[0].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (labels.Skip(1).Any(s => string.Equals(s.TrimEnd('.'), Session.UpdateBridge.Host, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Bu sunucu için bir hosts kaydı zaten var.");
        }
        try { file.Write(Marker); file.Flush(); }
        catch
        {
            file.SetLength(before.Length);
            throw;
        }
    }

    internal static bool Remove(Stream file)
    {
        var data = Snapshot(file);
        // A text editor can change line endings or append other records during the session.
        var bytes = data.AsSpan();
        var line = Encoding.ASCII.GetBytes(Line);
        int position = bytes.IndexOf(line);
        if (position == -1)
        {
            if (Encoding.UTF8.GetString(data).Contains("Turna temporary update", StringComparison.Ordinal))
                throw new IOException("Geçici kayıt değiştirildi.");
            return false;
        }
        int end = position + line.Length;
        if ((position > 0 && data[position - 1] != 10) ||
            (end < data.Length && data[end] != 13 && data[end] != 10) || bytes[end..].IndexOf(line) >= 0)
            throw new IOException("Geçici kayıt değiştirildi.");
        if (position >= 2 && bytes[(position - 2)..].StartsWith(Marker))
        {
            end += 2;
            // Keep a separator if another program has appended a line to a file
            // whose original last line did not have a line ending.
            if (end == bytes.Length || position == 2 || bytes[position - 3] == 10 ||
                bytes[end] is 10 or 13) position -= 2;
        }
        else if (end < data.Length)
        {
            if (data[end] == 13) end++;
            if (end < data.Length && data[end] == 10) end++;
        }
        file.Position = position;
        if (end != bytes.Length) file.Write(bytes[end..]);
        file.SetLength(position + bytes.Length - end);
        file.Flush();
        return true;
    }

    public static void AddTemporaryEntry()
    {
        using var file = Open();
        Add(file);
    }

    public static void RemoveTemporaryEntry()
    {
        using var file = Open();
        Remove(file);
    }
}
