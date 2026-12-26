using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Security.AccessControl;
using Microsoft.Win32.SafeHandles;
using Turna.Core;

namespace Turna;

internal static class UpdateHelper
{
    internal const string Command = "--update-helper";
    internal const int DurationSeconds = 180;
    private const int Restored = 0, Failed = 1, Conflict = 2, CleanupFailed = 3;
    private static string Name(Guid id) => "Turna-Updates-" + id.ToString("N");

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeServerProcessId(SafePipeHandle handle, out int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(SafePipeHandle handle, out int pid);

    // The helper never runs the application UI, opens the network or launches Discord.
    // The only value accepted from the caller is a random pipe ID. EOF also ends the lease.
    internal static async Task<int> RunElevatedAsync(Guid id)
    {
        bool inserted = false;
        int stage = 10;
        using var pipe = new NamedPipeClientStream(".", Name(id), PipeDirection.InOut,
            PipeOptions.Asynchronous, TokenImpersonationLevel.Identification);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(DurationSeconds + 10));
        try
        {
            await pipe.ConnectAsync(5000, timeout.Token).ConfigureAwait(false);
            stage = 11;
            if (!GetNamedPipeServerProcessId(pipe.SafePipeHandle, out int pid)) return stage;
            using var owner = Process.GetProcessById(pid);
            if (!string.Equals(owner.MainModule?.FileName, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase))
                return stage;
            stage = 12;
            var command = new byte[1];
            if (await pipe.ReadAsync(command, timeout.Token).ConfigureAwait(false) != 1) return Failed;
            if (command[0] == 0) return Restored;
            stage = 13;
            if (command[0] == 2)
            {
                UpdateHosts.RemoveTemporaryEntry();
                return Restored;
            }
            if (command[0] != 1) return Failed;
            try { UpdateHosts.AddTemporaryEntry(); }
            catch (InvalidOperationException) { return Conflict; }
            inserted = true;
            timeout.CancelAfter(TimeSpan.FromSeconds(DurationSeconds));
            await pipe.WriteAsync(new byte[] { 1 }, timeout.Token).ConfigureAwait(false);
            await pipe.ReadAsync(command, timeout.Token).ConfigureAwait(false);
        }
        catch (Exception) when (inserted) { /* Disconnected or expired. Restore below. */ }
        catch (Exception) { return stage; }

        for (int retry = 0; retry < 12; retry++)
        {
            try { UpdateHosts.RemoveTemporaryEntry(); return Restored; }
            catch (Exception) { await Task.Delay(250).ConfigureAwait(false); }
        }
        return CleanupFailed;
    }

    public static async Task RunAsync(Action? ready, CancellationToken ct, bool dryRun = false)
    {
        var id = Guid.NewGuid();
        // CurrentUserOnly would also require the same elevation on Windows. Use the user's
        // SID, then authenticate the peer by the exact child PID returned by ShellExecute.
        using var identity = WindowsIdentity.GetCurrent();
        var acl = new PipeSecurity();
        acl.SetAccessRuleProtection(true, false);
        acl.AddAccessRule(new PipeAccessRule(identity.User!, PipeAccessRights.FullControl, AccessControlType.Allow));
        using var pipe = NamedPipeServerStreamAcl.Create(Name(id), PipeDirection.InOut, 1, PipeTransmissionMode.Byte,
            PipeOptions.Asynchronous | PipeOptions.FirstPipeInstance, 0, 0, acl);
        var info = new ProcessStartInfo(Environment.ProcessPath!)
        {
            UseShellExecute = !dryRun, Verb = dryRun ? "" : "runas",
            ArgumentList = { Command, id.ToString("N") }
        };
        ct.ThrowIfCancellationRequested();
        using var child = await Task.Run(() => Process.Start(info), ct)
            ?? throw new InvalidOperationException("Windows onayı alınamadı.");
        var exit = child.WaitForExitAsync();
        try
        {
            using var setup = CancellationTokenSource.CreateLinkedTokenSource(ct);
            setup.CancelAfter(TimeSpan.FromSeconds(15));
            var connection = pipe.WaitForConnectionAsync(setup.Token);
            if (await Task.WhenAny(connection, exit) == connection)
            {
                await connection;
                if (!GetNamedPipeClientProcessId(pipe.SafePipeHandle, out int pid) || pid != child.Id)
                    throw new InvalidOperationException("Yardımcı işlem doğrulanamadı.");
                byte command = dryRun ? (byte)0 : ready == null ? (byte)2 : (byte)1;
                await pipe.WriteAsync(new[] { command }, setup.Token);
                if (ready != null)
                {
                    var signal = new byte[1];
                    if (await pipe.ReadAsync(signal, setup.Token) == 1 && signal[0] == 1)
                    {
                        ready();
                        await Task.WhenAny(exit, Task.Delay(TimeSpan.FromSeconds(DurationSeconds), ct));
                    }
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (IOException) { /* The helper returns a specific status below. */ }
        finally
        {
            pipe.Dispose();
            await exit.WaitAsync(TimeSpan.FromSeconds(12));
        }
        if (child.ExitCode != Restored)
            throw new InvalidOperationException(child.ExitCode switch
            {
                Conflict => "Bu adres için mevcut bir hosts kaydı var. Turna değiştirmedi.",
                CleanupFailed => "Kayıt kaldırılamadı. Ayarlar’dan geçici kaydı temizle.",
                10 or 11 or 12 => $"Yardımcı işlemle iletişim kurulamadı (H{child.ExitCode}).",
                13 => "Windows hosts dosyasının güncellenmesine izin vermedi (H13).",
                _ => $"Geçici kayıt değiştirilemedi (H{child.ExitCode}). Windows izinlerini kontrol et."
            });
    }
}
