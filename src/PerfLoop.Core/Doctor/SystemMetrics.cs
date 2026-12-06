using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PerfLoop.Core.Doctor;

/// <summary>Real, measurable machine state. Before/after pairs of these are what we show as "results" - never estimates.</summary>
public sealed record Metrics(double RamUsedMb, double RamTotalMb, int Processes, int StartupEnabled, double SystemFreeGb);

public static class SystemMetrics
{
    [StructLayout(LayoutKind.Sequential)]
    private struct MEMORYSTATUSEX { public uint dwLength, dwMemoryLoad; public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual; }
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref MEMORYSTATUSEX s);

    public static (double usedMb, double totalMb) Ram()
    {
        var m = new MEMORYSTATUSEX { dwLength = (uint)Marshal.SizeOf<MEMORYSTATUSEX>() };
        if (!GlobalMemoryStatusEx(ref m)) return (0, 0);
        return ((m.ullTotalPhys - m.ullAvailPhys) / 1048576.0, m.ullTotalPhys / 1048576.0);
    }

    public static Metrics Capture()
    {
        var (u, t) = Ram();
        int n = 0; foreach (var p in Process.GetProcesses()) { n++; p.Dispose(); }
        int startup = 0; try { startup = Startup.StartupManager.List().Count(i => i.Enabled); } catch { }
        double free = 0; try { free = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!).AvailableFreeSpace / 1073741824.0; } catch { }
        return new Metrics(u, t, n, startup, free);
    }
}
