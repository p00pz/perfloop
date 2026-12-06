using System.Windows;
using System.Windows.Threading;
using PerfLoop.Core.Audit;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Doctor;
using PerfLoop.Core.Sensors;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.App.Services;

public sealed record LiveState(SystemSnapshot Snap, IReadOnlyList<Finding> Findings, Health Health);
public sealed record ScanStage(int Step, int Total, string Text, bool Done);

/// <summary>Shared app services: one sensor session, one tweak engine, one live monitor.</summary>
public static class Svc
{
    public static readonly SensorService Sensors = new();
    public static readonly TweakEngine Engine = new();
    public static readonly IReadOnlyList<Tweak> Catalog = TweakCatalog.Load();
    public static readonly LiveMonitor Monitor = new();
    public static IUiHost Ui { get; set; } = null!;
}

public interface IUiHost
{
    /// <param name="timeoutSec">&gt;0: auto-answers "no" after that many seconds (used for risky display changes).</param>
    Task<bool> Confirm(string title, string body, IEnumerable<string> bullets, string okText, int timeoutSec = 0, bool showCancel = true);
    void Toast(string message, bool good = true);
    void Navigate(string page);
    /// <summary>Shows a centered spinner + text while a long job runs. Dispose the result to hide it; call Update to change the text.</summary>
    IBusy Busy(string text);
}

public interface IBusy : IDisposable { void Update(string text); }

public sealed class LiveMonitor
{
    public const int Cap = Controls.Sparkline.Capacity;
    public readonly List<double> Cpu = new(), Gpu = new(), Ram = new(), CpuTemp = new(), GpuTemp = new(), Vram = new(), Disk = new();
    public LiveState? Latest { get; private set; }
    public event Action<LiveState>? Updated;
    private CancellationTokenSource? _cts;
    private IReadOnlyList<ProcInfo> _procs = Array.Empty<ProcInfo>();
    private int _pending;
    private string? _game, _gamePath;
    private HardwareFacts? _facts;
    private DoctorFacts? _doctor;
    /// <summary>Latest doctor facts (heavy apps, drive type, RAM size...). Null until the first scan finishes.</summary>
    public DoctorFacts? Doctor => _doctor;
    /// <summary>Latest hardware facts (display, RAM modules, GPUs, free disk space). Null until the scan reaches that step.</summary>
    public HardwareFacts? Facts => _facts;
    private volatile bool _auditDirty = true;
    private volatile bool _dirty = true;
    private volatile bool _scanning;
    /// <summary>How many safe gaming tweaks are not applied yet.</summary>
    public int Pending => _pending;

    /// <summary>Call after applying/reverting tweaks so the health score re-counts pending tweaks.</summary>
    public void Invalidate() => _dirty = true;
    /// <summary>Re-reads hardware facts (display, RAM, GPU, disk) on the next tick, e.g. after a fix changed them.</summary>
    public void RefreshAudit() => _auditDirty = true;

    public const int ScanSteps = 4;
    /// <summary>Progress of the first full scan (so the UI can show real steps instead of looking frozen).</summary>
    public ScanStage Scan { get; private set; } = new(0, ScanSteps, Loc.T("نبدأ الفحص…"), false);
    public event Action<ScanStage>? ScanChanged;
    private void SetScan(int step, string text, bool done = false)
    {
        var s = new ScanStage(step, ScanSteps, text, done);
        Application.Current.Dispatcher.InvokeAsync(() => { Scan = s; ScanChanged?.Invoke(s); });
    }

    private async Task RefreshProcsAsync()
    {
        _procs = await ProcessSampler.SampleAsync(900);
        var g0 = GameDetector.Find().FirstOrDefault(g => g.LikelyGame); _game = g0?.ProcessName; _gamePath = g0?.Path;
        var prev = _doctor; _doctor = await Task.Run(() => PcDoctor.Collect(_game, _procs, prev));
    }

    private async Task SampleAndPushAsync()
    {
        var snap = Svc.Sensors.Read(_procs);
        // "playing" = a D3D/Vulkan app is open AND the machine is actually under graphics/CPU load
        bool playing = _game is not null && ((snap.GpuLoadPct ?? 0) >= 30 || (snap.CpuTotalLoadPct ?? 0) >= 40);
        snap = snap with { ActiveGame = playing ? _game : null, ActiveGamePath = playing ? _gamePath : null };
        var findings = Merge(DiagnosticEngine.Diagnose(snap), (_facts is null ? Array.Empty<Finding>() : SystemAudit.Evaluate(_facts, snap.ActiveGamePath)).Concat(_doctor is null ? Array.Empty<Finding>() : PcDoctor.Evaluate(_doctor, snap.RamUsedPct)).ToList());
        var state = new LiveState(snap, findings, HealthScore.Compute(findings, _pending));
        await Application.Current.Dispatcher.InvokeAsync(() => Push(state));
    }

    /// <summary>The visible scan (first launch, or the "scan again" button): sensors first so numbers appear fast, slower checks follow.</summary>
    private async Task RunScanAsync(CancellationToken ct)
    {
        _scanning = true;
        try
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            try { SetScan(1, Loc.T("نقرأ حرارة المعالج وكرت الشاشة…")); await SampleAndPushAsync(); } catch (Exception ex) { App.Log("scan step 1", ex); }
            try { SetScan(2, Loc.T("نشوف وش البرامج المفتوحة وكم تاخذ من الذاكرة…")); await RefreshProcsAsync(); } catch (Exception ex) { App.Log("scan step 2", ex); }
            try { SetScan(3, Loc.T("نفحص القرص والذاكرة وإعدادات الشاشة…")); _facts = await Task.Run(SystemAudit.Collect); _auditDirty = false; _pending = CountPending(); _dirty = false; } catch (Exception ex) { App.Log("scan step 3", ex); }
            try { SetScan(4, Loc.T("نجهّز لك التقرير…")); await SampleAndPushAsync(); await Task.Delay(350, ct); } catch (Exception ex) { App.Log("scan step 4", ex); }
            SetScan(ScanSteps, Loc.T("تم الفحص"), true);
            App.Log($"scan finished in {sw.ElapsedMilliseconds} ms");
        }
        finally { _scanning = false; }
    }

    /// <summary>Runs the full visible scan again (the "scan again" button).</summary>
    public void Rescan() { if (_scanning || _cts is null) return; var ct = _cts.Token; _ = Task.Run(() => RunScanAsync(ct), ct); }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource(); var ct = _cts.Token;
        _ = Task.Run(async () =>
        {
            await RunScanAsync(ct);

            int tick = 1;
            while (!ct.IsCancellationRequested)
            {
                try { await Task.Delay(1000, ct); } catch { break; }
                if (_scanning) { tick++; continue; }
                try
                {
                    if (tick % 8 == 0) await RefreshProcsAsync();
                    if (_auditDirty || tick % 60 == 0) { _auditDirty = false; _facts = await Task.Run(SystemAudit.Collect); }
                    if (_dirty || tick % 10 == 0) { _pending = CountPending(); _dirty = false; }
                    await SampleAndPushAsync();
                }
                catch (TaskCanceledException) { }
                catch { /* a failed tick must never kill the loop */ }
                tick++;
            }
        }, ct);
    }

    /// <summary>Audit findings are about the machine itself; the generic "no bottleneck" line is dropped when they exist.</summary>
    private static IReadOnlyList<Finding> Merge(IReadOnlyList<Finding> diag, IReadOnlyList<Finding> audit)
    {
        if (audit.Count == 0) return diag;
        return audit.Concat(diag.Where(f => f.Code != "ok")).OrderByDescending(f => f.Severity).ToList();
    }

    private static int CountPending()
    {
        int n = 0;
        foreach (var t in Svc.Catalog)
            if (t.Risk == Risk.Low && t.MinProfile <= Profile.Gaming) { try { if (!Svc.Engine.IsApplied(t)) n++; } catch { } }
        return n;
    }

    private void Push(LiveState s)
    {
        Latest = s;
        void Add(List<double> l, double? v) { l.Add(v ?? 0); if (l.Count > Cap) l.RemoveAt(0); }
        Add(Cpu, s.Snap.CpuTotalLoadPct); Add(Gpu, s.Snap.GpuLoadPct); Add(Ram, s.Snap.RamUsedPct);
        Add(Disk, s.Snap.DiskBusyPct); Add(CpuTemp, s.Snap.CpuTempC); Add(GpuTemp, s.Snap.GpuTempC); Add(Vram, s.Snap.GpuMemUsedPct);
        Updated?.Invoke(s);
    }

    public void Stop() { _cts?.Cancel(); _cts = null; }
}
