using System.Diagnostics;
using LibreHardwareMonitor.Hardware;

namespace PerfLoop.Core.Sensors;

public sealed record ProcInfo(string Name, int Pid, double CpuPct, double RamMb);

public sealed record SystemSnapshot(
    double? CpuTempC, double? CpuTotalLoadPct, double? CpuMaxCoreLoadPct, double? CpuClockMHz, double? CpuPowerW,
    double? GpuTempC, double? GpuLoadPct, double? GpuClockMHz, double? GpuMemUsedPct,
    double? RamUsedPct, double? DiskBusyPct, string? PowerScheme, IReadOnlyList<ProcInfo> TopProcesses, string? ActiveGame = null, string? ActiveGamePath = null, string? CpuName = null, string? GpuName = null);

/// <summary>Reads hardware sensors through LibreHardwareMonitorLib (MPL-2.0, used unmodified). Needs Administrator for CPU temps/power.</summary>
public sealed class SensorService : IDisposable
{
    private readonly Computer _pc = new()
    { IsCpuEnabled = true, IsGpuEnabled = true, IsMemoryEnabled = true, IsStorageEnabled = false, IsMotherboardEnabled = false };
    private PerformanceCounter? _disk;
    private bool _open;

    // Nothing heavy in the constructor: the window must appear instantly. Counters and the hardware probe open on the first background read.
    private void EnsureOpen()
    {
        if (_open) return;
        try { _disk = new PerformanceCounter("PhysicalDisk", "% Idle Time", "_Total"); _disk.NextValue(); } catch { }
        _pc.Open(); _open = true;
    }

    private sealed class UpdateVisitor : IVisitor
    {
        public void VisitComputer(IComputer c) => c.Traverse(this);
        public void VisitHardware(IHardware h) { h.Update(); foreach (var s in h.SubHardware) s.Accept(this); }
        public void VisitSensor(ISensor s) { }
        public void VisitParameter(IParameter p) { }
    }

    private static IEnumerable<IHardware> Flatten(IEnumerable<IHardware> hw) =>
        hw.SelectMany(h => new[] { h }.Concat(Flatten(h.SubHardware)));

    public SystemSnapshot Read(IReadOnlyList<ProcInfo>? procs = null)
    {
        EnsureOpen();
        _pc.Accept(new UpdateVisitor());
        var all = Flatten(_pc.Hardware).ToList();
        var cpu = all.FirstOrDefault(h => h.HardwareType == HardwareType.Cpu);
        var gpu = all.FirstOrDefault(h => h.HardwareType is HardwareType.GpuNvidia or HardwareType.GpuAmd or HardwareType.GpuIntel);
        var mem = all.FirstOrDefault(h => h.HardwareType == HardwareType.Memory);

        static float? Get(IHardware? h, SensorType t, Func<string, bool> name) =>
            h?.Sensors.Where(s => s.SensorType == t && s.Value.HasValue && name(s.Name)).Select(s => s.Value).FirstOrDefault();

        // CPU temp: prefer package/Tctl/Tdie, fall back to hottest temp sensor
        var cpuTemp = Get(cpu, SensorType.Temperature, n => n.Contains("Package") || n.Contains("Tctl") || n.Contains("Tdie"))
                      ?? cpu?.Sensors.Where(s => s.SensorType == SensorType.Temperature && s.Value.HasValue).Select(s => s.Value).DefaultIfEmpty(null).Max();
        var coreLoads = cpu?.Sensors.Where(s => s.SensorType == SensorType.Load && s.Name.StartsWith("CPU Core #") && s.Value.HasValue).Select(s => s.Value!.Value).ToList();
        var clk = cpu?.Sensors.Where(s => s.SensorType == SensorType.Clock && s.Name.StartsWith("Core #") && s.Value.HasValue).Select(s => s.Value!.Value).ToList();

        // LHM reports 0 when a sensor can't be read (no admin / driver blocked). Treat that as "unknown", never as 0°C.
        static double? Valid(double? v) => v is > 0 ? v : null;
        return new SystemSnapshot(
            Valid(cpuTemp), Get(cpu, SensorType.Load, n => n == "CPU Total"),
            coreLoads is { Count: > 0 } ? coreLoads.Max() : null,
            clk is { Count: > 0 } ? Valid(clk.Max()) : null,
            Valid(Get(cpu, SensorType.Power, n => n.Contains("Package"))),
            Valid(Get(gpu, SensorType.Temperature, n => n == "GPU Core")), Get(gpu, SensorType.Load, n => n == "GPU Core"),
            Get(gpu, SensorType.Clock, n => n == "GPU Core"), Get(gpu, SensorType.Load, n => n == "GPU Memory"),
            Get(mem, SensorType.Load, n => n == "Memory"),
            _disk is null ? null : Math.Clamp(100 - _disk.NextValue(), 0, 100),   // Task-Manager style "active time" = 100 - idle (the "% Disk Time" counter is unreliable)
            Tweaks.TweakEngine.ActivePowerScheme(), procs ?? Array.Empty<ProcInfo>(), null, null, cpu?.Name, gpu?.Name);
    }

    /// <summary>Re-probes hardware, e.g. right after the PawnIO driver was installed so CPU sensors appear without restarting the app.</summary>
    public void Reopen() { if (_open) _pc.Close(); _open = false; EnsureOpen(); }

    public void Dispose() { if (_open) _pc.Close(); _disk?.Dispose(); }
}

/// <summary>Samples per-process CPU% over an interval (needs two samples).</summary>
public static class ProcessSampler
{
    public static async Task<IReadOnlyList<ProcInfo>> SampleAsync(int intervalMs = 1500, int top = 8)
    {
        var first = new Dictionary<int, (TimeSpan cpu, string name)>();
        foreach (var p in Process.GetProcesses())
            try { first[p.Id] = (p.TotalProcessorTime, p.ProcessName); } catch { } finally { p.Dispose(); }
        var sw = Stopwatch.StartNew();
        await Task.Delay(intervalMs);
        var el = sw.Elapsed.TotalMilliseconds * Environment.ProcessorCount;
        var res = new List<ProcInfo>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                if (first.TryGetValue(p.Id, out var f) && p.Id != Environment.ProcessId)
                    res.Add(new ProcInfo(f.name, p.Id, 100 * (p.TotalProcessorTime - f.cpu).TotalMilliseconds / el, p.WorkingSet64 / 1048576.0));
            }
            catch { }
            finally { p.Dispose(); }
        }
        return res.OrderByDescending(r => r.CpuPct).ThenByDescending(r => r.RamMb).Take(top).ToList();
    }

    public static IReadOnlyList<ProcInfo> TopRam(int top = 8)
    {
        var res = new List<ProcInfo>();
        foreach (var p in Process.GetProcesses())
            try { res.Add(new ProcInfo(p.ProcessName, p.Id, 0, p.WorkingSet64 / 1048576.0)); } catch { } finally { p.Dispose(); }
        return res.OrderByDescending(r => r.RamMb).Take(top).ToList();
    }
}
