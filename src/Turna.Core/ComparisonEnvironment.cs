using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Turna.Core;

// Detect known conflicts, not the path of an individual packet. An open management window
// alone is insufficient. No process details, file paths or PIDs go into the result.
internal sealed record ComparisonEnvironment(ComparisonMode Mode, string Engine, int Pid, string? Error = null)
{
    private const string Unknown = "Etkin ağ aracı doğrulanamadı. Ölçüm yapılmadı.";
    private const string Mixed = "Birden fazla ağ aracı etkin. Ölçüm için tek bir araç kullanın.";
    private const string Tunnel = "Uygulamaya özel tüneller bu sistem testinde karşılaştırılamaz.";
    private static readonly string[] Engines = ["goodbyedpi", "zapret", "zapret2"];
    private static readonly string[] Tunnels =
        ["ByeDPI", "ProxiFyreService", "WireSockConnectService", "wiresock-client-service"];

    internal string? BlockReason(ComparisonMode requested)
    {
        if (Error != null) return Error;
        if (requested == Mode) return null;
        return Mode != ComparisonMode.Turna
            ? $"{Engine} etkin. Önce diğer aracı kapatın."
            : requested == ComparisonMode.GoodbyeDPI
                ? "Çalışan bir GoodbyeDPI işlemi bulunamadı."
                : "SplitWire için sistem geneli Zapret, Zapret 2 veya GoodbyeDPI hizmeti gerekli.";
    }

    private static ComparisonEnvironment Block(string reason) => new(default, "", 0, reason);

    internal static ComparisonEnvironment Classify(string? process, int pid, bool splitWirePath,
        string? service, int servicePid)
    {
        if (process == null && service == null) return new(ComparisonMode.Turna, "Turna", 0);
        if (process == null || pid <= 0 || service != null && servicePid != pid) return Block(Unknown);
        if (!splitWirePath)
            return process == "goodbyedpi" && service is null or "goodbyedpi"
                ? new(ComparisonMode.GoodbyeDPI, "GoodbyeDPI", pid)
                : Block(Unknown);
        // SplitWire itself may install GoodbyeDPI. Match the active service to its binary.
        return (service, process) switch
        {
            ("goodbyedpi", "goodbyedpi") => new(ComparisonMode.SplitWire, "SplitWire · GoodbyeDPI", pid),
            ("zapret", "winws") => new(ComparisonMode.SplitWire, "SplitWire · Zapret", pid),
            ("zapret2", "winws2" or "winws") => new(ComparisonMode.SplitWire, "SplitWire · Zapret 2", pid),
            _ => Block(Unknown)
        };
    }

    internal static ComparisonEnvironment Read()
    {
        if (!OperatingSystem.IsWindows()) return Block("Canlı karşılaştırma Windows gerektirir.");
        try
        {
            using var manager = OpenSCManagerW(null, null, 1); // SC_MANAGER_CONNECT
            if (manager.IsInvalid) return Block(Unknown);
            if (Tunnels.Any(name => ServicePid(manager, name) != 0)) return Block(Tunnel);
            string? service = null;
            int servicePid = 0;
            foreach (string name in Engines)
            {
                int running = ServicePid(manager, name);
                if (running == 0) continue;
                if (service != null) return Block(Mixed);
                (service, servicePid) = (name, running);
            }

            string? process = null;
            int pid = 0;
            var processes = Process.GetProcesses();
            try
            {
                foreach (var p in processes)
                {
                    string name = p.ProcessName.ToLowerInvariant();
                    if (name is "ciadpi" or "proxifyre" or "drover" or "wiresock-client" or "sing-box")
                        return Block(Tunnel);
                    if (name is not ("goodbyedpi" or "winws" or "winws2")) continue;
                    if (process != null) return Block(Mixed);
                    (process, pid) = (name, p.Id);
                }
            }
            finally { foreach (var p in processes) p.Dispose(); }
            return Classify(process, pid, pid > 0 && IsSplitWire(pid), service, servicePid);
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or UnauthorizedAccessException)
        {
            return Block(Unknown);
        }
    }

    private static bool IsSplitWire(int pid)
    {
        using var handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
        int length = 32768;
        var buffer = new char[length];
        if (handle.IsInvalid || !QueryFullProcessImageNameW(handle, 0, buffer, ref length))
            throw new Win32Exception();
        return buffer.AsSpan(0, length).Contains(@"\SplitWire-Turkey\", StringComparison.OrdinalIgnoreCase);
    }

    private static int ServicePid(ServiceHandle manager, string name)
    {
        using var service = OpenServiceW(manager, name, 4); // SERVICE_QUERY_STATUS
        if (service.IsInvalid)
        {
            if (Marshal.GetLastPInvokeError() == 1060) return 0; // ERROR_SERVICE_DOES_NOT_EXIST
            throw new Win32Exception();
        }
        if (!QueryServiceStatusEx(service, 0, out var status, Marshal.SizeOf<ServiceStatus>(), out _))
            throw new Win32Exception();
        return status.State switch
        {
            1 => 0, // SERVICE_STOPPED
            4 when status.ProcessId > 0 => status.ProcessId, // SERVICE_RUNNING
            _ => throw new InvalidOperationException() // Paused, pending or invalid
        };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ServiceStatus
    {
        public int Type, State, Controls, Error, SpecificError, CheckPoint, WaitHint, ProcessId, Flags;
    }

    private sealed class ServiceHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public ServiceHandle() : base(true) { }
        protected override bool ReleaseHandle() => CloseServiceHandle(handle);
    }

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern ServiceHandle OpenSCManagerW(string? machine, string? database, int access);
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern ServiceHandle OpenServiceW(ServiceHandle manager, string name, int access);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool QueryServiceStatusEx(ServiceHandle service, int level, out ServiceStatus status,
        int size, out int needed);
    [DllImport("advapi32.dll")]
    private static extern bool CloseServiceHandle(IntPtr handle);
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern SafeProcessHandle OpenProcess(int rights, bool inherit, int pid);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true, SetLastError = true)]
    private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags,
        [Out] char[] buffer, ref int length);
}
