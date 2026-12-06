using System.Diagnostics;

namespace PerfLoop.Core.Bench;

/// <summary>Captures frametimes of a running process with Intel PresentMon (user supplies PresentMon.exe, e.g. from CapFrameX's install).</summary>
public sealed class PresentMonRunner
{
    /// <summary>CapFrameX's signed PresentMon build, shipped inside PerfLoop (MIT, see Tools/PresentMon-LICENSE.txt).</summary>
    public static string BundledPath => Path.Combine(AppContext.BaseDirectory, "Tools", "CX-PresentMon-2.6.1-x64.exe");
    private readonly string _exe;
    public PresentMonRunner(string? presentMonExe = null)
    {
        _exe = presentMonExe ?? BundledPath;
        if (!File.Exists(_exe)) throw new FileNotFoundException("PresentMon not found", _exe);
    }

    public async Task<RunStats> CaptureAsync(string processName, int seconds, int delaySeconds = 0, CancellationToken ct = default)
    {
        var csv = Path.Combine(Path.GetTempPath(), $"perfloop_{Guid.NewGuid():N}.csv");
        var psi = new ProcessStartInfo(_exe,
            $"--session_name PerfLoop --stop_existing_session --process_name \"{processName}\" --output_file \"{csv}\" --delay {delaySeconds} --timed {seconds} --terminate_after_timed --no_console_stats")
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("PresentMon failed to start");
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        if (!File.Exists(csv)) throw new InvalidOperationException("PresentMon produced no output. Is the game running (and PerfLoop elevated)?");
        try { return FrametimeStats.Compute(PresentMonCsv.ReadFrametimes(csv)) with { DisplayLatencyMs = PresentMonCsv.ReadDisplayLatency(csv) }; } finally { File.Delete(csv); }
    }
}
