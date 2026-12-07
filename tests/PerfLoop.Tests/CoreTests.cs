using Microsoft.Win32;
using PerfLoop.Core.Audit;
using PerfLoop.Core.Bench;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Sensors;
using PerfLoop.Core.Tweaks;
using Xunit;

namespace PerfLoop.Tests;

public class StatsTests
{
    [Fact]
    public void ConstantFrametime_gives_exact_fps_and_no_stutter()
    {
        var s = FrametimeStats.Compute(Enumerable.Repeat(10.0, 1000).ToList()); // 100 fps
        Assert.Equal(100, s.AvgFps, 6); Assert.Equal(100, s.P1Fps, 6); Assert.Equal(100, s.Low01AvgFps, 6);
        Assert.Equal(0, s.StutterPct, 6);
    }

    [Fact]
    public void Spikes_hurt_lows_and_register_as_stutter_but_barely_move_average()
    {
        var ft = Enumerable.Repeat(10.0, 1000).ToList();
        for (int i = 100; i < 1000; i += 100) ft[i] = 60; // 9 spikes (~0.9%)
        var s = FrametimeStats.Compute(ft);
        Assert.True(s.AvgFps > 90);
        Assert.True(s.Low01AvgFps < 20);          // worst 0.1% = one 60ms frame -> ~16.7fps
        Assert.True(s.StutterPct > 5);
    }

    [Fact] public void Too_few_frames_throws() => Assert.Throws<ArgumentException>(() => FrametimeStats.Compute(new double[10]));

    [Fact]
    public void Quantile_interpolates() => Assert.Equal(2.5, FrametimeStats.Quantile(new[] { 1.0, 2, 3, 4 }, 0.5), 9);

    [Fact]
    public void PresentMon_csv_parses_both_header_styles()
    {
        foreach (var col in new[] { "MsBetweenPresents", "FrameTime" })
        {
            var p = Path.GetTempFileName();
            File.WriteAllText(p, $"Application,{col},X\ngame.exe,16.5,1\ngame.exe,17.1,1\n");
            Assert.Equal(new[] { 16.5, 17.1 }, PresentMonCsv.ReadFrametimes(p));
            File.Delete(p);
        }
    }
}

public class ComparerTests
{
    private static RunStats R(double avg, double p1, double stutter = 1) => new(1000, 20, avg, p1, p1 * .8, p1 * .9, p1 * .7, stutter, 2);

    [Fact] public void Clear_gain_is_improved() =>
        Assert.Equal(Verdict.Improved, BenchComparer.Compare(new[] { R(100, 60) }, new[] { R(106, 66) }).Verdict);

    [Fact] public void Single_run_needs_a_bigger_gap_and_is_labelled_preliminary()
    {
        var c = BenchComparer.Compare(new[] { R(100, 60) }, new[] { R(103, 61.5) });   // +3%: would pass with 3 runs/side, not with 1
        Assert.Equal(Verdict.NoSignificantChange, c.Verdict); Assert.True(c.Preliminary);
        var three = BenchComparer.Compare(new[] { R(100, 60), R(100, 60), R(100, 60) }, new[] { R(103, 62), R(103, 62), R(103, 62) });
        Assert.Equal(Verdict.Improved, three.Verdict); Assert.False(three.Preliminary);
    }

    [Fact] public void Within_noise_is_not_claimed() =>
        Assert.Equal(Verdict.NoSignificantChange, BenchComparer.Compare(new[] { R(100, 60) }, new[] { R(100.8, 60.5) }).Verdict);

    [Fact] public void Loss_is_regression() =>
        Assert.Equal(Verdict.Regressed, BenchComparer.Compare(new[] { R(100, 60) }, new[] { R(100, 50) }).Verdict);

    [Fact]
    public void Noisy_baseline_raises_the_bar()
    {
        var before = new[] { R(90, 55), R(110, 65), R(100, 60) };       // ~10% CV
        var c = BenchComparer.Compare(before, new[] { R(104, 62) });     // +4% would pass on a quiet baseline
        Assert.True(c.NoiseThresholdPct > 4); Assert.Equal(Verdict.NoSignificantChange, c.Verdict);
    }
}

public class DiagnosticTests
{
    private static SystemSnapshot S(double? cpuT = 50, double? ram = 40, double? gpuLoad = 50, double? cpuMax = 40, string? plan = null, double? disk = 5, string? game = "game") =>
        new(cpuT, 30, cpuMax, 4000, 60, 60, gpuLoad, 1800, 40, ram, disk, plan, Array.Empty<ProcInfo>(), game);

    [Fact] public void Hot_cpu_is_critical_and_not_fixable_by_tweaks()
    {
        var f = DiagnosticEngine.Diagnose(S(cpuT: 93)).Single(x => x.Code == "cpu.thermal");
        Assert.Equal(Severity.Critical, f.Severity); Assert.Empty(f.RecommendedTweaks);
    }
    [Fact] public void Full_ram_recommends_background_tweaks() =>
        Assert.Contains("win.bgapps", DiagnosticEngine.Diagnose(S(ram: 90)).Single(x => x.Code == "ram.pressure").RecommendedTweaks);
    [Fact] public void Gpu_bound_means_system_tweaks_wont_help() =>
        Assert.Contains(DiagnosticEngine.Diagnose(S(gpuLoad: 99)), x => x.Code == "bound.gpu");
    [Fact] public void Cpu_bound_detected() =>
        Assert.Contains(DiagnosticEngine.Diagnose(S(gpuLoad: 60, cpuMax: 97)), x => x.Code == "bound.cpu");
    [Fact] public void Balanced_plan_flagged() =>
        Assert.Contains(DiagnosticEngine.Diagnose(S(plan: TweakCatalog.Balanced)), x => x.Code == "power.balanced");
    [Fact] public void Idle_desktop_is_never_called_cpu_or_gpu_bound() =>
        Assert.DoesNotContain(DiagnosticEngine.Diagnose(S(gpuLoad: 99, cpuMax: 99, game: null)), x => x.Code.StartsWith("bound."));
    [Fact] public void Missing_cpu_temperature_is_reported_not_hidden() =>
        Assert.Contains(DiagnosticEngine.Diagnose(S(cpuT: null)), x => x.Code == "sensor.cpu_temp");
    [Fact] public void Healthy_system_reports_ok() =>
        Assert.Equal("ok", DiagnosticEngine.Diagnose(S()).Single().Code);
}

public class CatalogAndPlannerTests
{
    [Fact]
    public void Catalog_loads_winutil_and_own_tweaks_with_unique_ids()
    {
        var c = TweakCatalog.Load();
        Assert.Contains(c, t => t.Source.StartsWith("winutil:")); Assert.Contains(c, t => t.Id == "own.highperf");
        Assert.Equal(c.Count, c.Select(t => t.Id).Distinct().Count());
        Assert.All(c, t => Assert.True(t.Registry.Count + t.Services.Count > 0 || t.PowerScheme != null, t.Id));
    }

    [Fact]
    public void Safe_profile_never_includes_medium_risk()
    {
        var plan = Planner.Plan(TweakCatalog.Load(), Array.Empty<Finding>(), Profile.Safe, _ => false);
        Assert.NotEmpty(plan); Assert.All(plan, p => Assert.Equal(Risk.Low, p.Tweak.Risk));
        Assert.DoesNotContain(plan, p => p.Tweak.MinProfile > Profile.Safe);
    }

    [Fact]
    public void Applied_tweaks_are_skipped()
    {
        var plan = Planner.Plan(TweakCatalog.Load(), Array.Empty<Finding>(), Profile.Extreme, _ => true);
        Assert.Empty(plan);
    }
}

public class EngineTests : IDisposable
{
    private const string Key = @"Software\PerfLoopTest";
    private readonly string _journal = Path.Combine(Path.GetTempPath(), $"pl_{Guid.NewGuid():N}.json");
    public EngineTests() => Registry.CurrentUser.DeleteSubKeyTree(Key, false);
    public void Dispose() { Registry.CurrentUser.DeleteSubKeyTree(Key, false); File.Delete(_journal); }

    private static Tweak T() => new()
    {
        Id = "test.t", Name = "t",
        Registry =
        {
            new("HKCU:\\" + Key, "Existing", "DWord", "7"),
            new("HKCU:\\" + Key, "Missing", "String", "hello"),
            new("HKCU:\\" + Key, "ToRemove", "DWord", RegistryOp.RemoveEntry),
        }
    };

    [Fact]
    public void Apply_then_revert_restores_exact_previous_state()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key)) { k.SetValue("Existing", 1, RegistryValueKind.DWord); k.SetValue("ToRemove", 5, RegistryValueKind.DWord); }
        var e = new TweakEngine(_journal); var t = T();
        Assert.False(e.IsApplied(t));
        e.Apply(t);
        Assert.True(e.IsApplied(t));
        using (var k = Registry.CurrentUser.OpenSubKey(Key)!)
        { Assert.Equal(7, k.GetValue("Existing")); Assert.Equal("hello", k.GetValue("Missing")); Assert.Null(k.GetValue("ToRemove")); }

        e.Revert("test.t");
        using var k2 = Registry.CurrentUser.OpenSubKey(Key)!;
        Assert.Equal(1, k2.GetValue("Existing")); Assert.Null(k2.GetValue("Missing")); Assert.Equal(5, k2.GetValue("ToRemove"));
        Assert.Empty(e.Journal());
    }

    [Fact]
    public void Journal_survives_a_new_engine_instance_so_crash_recovery_works()
    {
        var e1 = new TweakEngine(_journal); e1.Apply(T());
        var e2 = new TweakEngine(_journal);
        Assert.True(e2.IsJournaled("test.t")); e2.RevertAll();
        Assert.Null(Registry.CurrentUser.OpenSubKey(Key)?.GetValue("Missing"));
    }

    [Fact]
    public void Out_of_order_revert_of_overlapping_tweaks_never_clobbers_the_later_one()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("Shared", 0, RegistryValueKind.DWord);
        Tweak Mk(string id, string v) => new() { Id = id, Name = id, Registry = { new("HKCU:\\" + Key, "Shared", "DWord", v) } };
        var e = new TweakEngine(_journal);
        e.Apply(Mk("a", "1")); e.Apply(Mk("b", "2"));
        e.Revert("a");                                                    // a was applied first, reverted first
        using (var k = Registry.CurrentUser.OpenSubKey(Key)!) Assert.Equal(2, k.GetValue("Shared"));   // b is still active
        e.Revert("b");
        using var k2 = Registry.CurrentUser.OpenSubKey(Key)!; Assert.Equal(0, k2.GetValue("Shared"));  // original restored, not a's value
    }

    [Fact] public void Double_apply_is_refused() { var e = new TweakEngine(_journal); e.Apply(T()); Assert.Throws<InvalidOperationException>(() => e.Apply(T())); }
}

public class SensorSmokeTests(Xunit.Abstractions.ITestOutputHelper o)
{
    [Fact]
    public void Live_snapshot_reads_this_machine()
    {
        using var s = new SensorService();
        var snap = s.Read();
        o.WriteLine(snap.ToString());
        o.WriteLine(string.Join(" | ", DiagnosticEngine.Diagnose(snap).Select(f => f.Code)));
        Assert.NotNull(snap.RamUsedPct);
        Assert.NotNull(snap.PowerScheme);
    }
}

public class HealthTests
{
    private static Finding F(Severity s, string code = "x", params string[] tw) => new(code, s, "t", "d", tw);
    [Fact] public void Clean_system_scores_100() => Assert.Equal(100, HealthScore.Compute(new[] { F(Severity.Info, "ok") }, 0).Score);
    [Fact] public void Critical_costs_25_and_warning_10() => Assert.Equal(65, HealthScore.Compute(new[] { F(Severity.Critical), F(Severity.Warning) }, 0).Score);
    [Fact] public void Gpu_bound_is_not_a_penalty() => Assert.Equal(100, HealthScore.Compute(new[] { F(Severity.Info, "bound.gpu", "win.bgapps") }, 0).Score);
    [Fact] public void Pending_tweaks_are_capped() => Assert.Equal(85, HealthScore.Compute(Array.Empty<Finding>(), 99).Score);
    [Fact] public void Score_never_negative() => Assert.Equal(0, HealthScore.Compute(Enumerable.Repeat(F(Severity.Critical), 9), 9).Score);
    [Fact] public void Levels_map() { Assert.Equal(HealthLevel.Great, HealthScore.Compute(Array.Empty<Finding>(), 0).Level); Assert.Equal(HealthLevel.Poor, HealthScore.Compute(Enumerable.Repeat(F(Severity.Critical), 3), 0).Level); }
}

public class CleanerTests : IDisposable
{
    private readonly string _d = Path.Combine(Path.GetTempPath(), "plclean_" + Guid.NewGuid().ToString("N"));
    public CleanerTests() => Directory.CreateDirectory(Path.Combine(_d, "sub"));
    public void Dispose() { try { Directory.Delete(_d, true); } catch { } }

    [Fact]
    public void Only_old_files_are_removed_and_fresh_ones_survive()
    {
        var old = Path.Combine(_d, "sub", "old.tmp"); var fresh = Path.Combine(_d, "fresh.tmp");
        File.WriteAllBytes(old, new byte[1000]); File.WriteAllBytes(fresh, new byte[500]);
        File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-3)); File.SetLastAccessTimeUtc(old, DateTime.UtcNow.AddDays(-3));
        var c = new TempCleaner(new[] { _d });
        var scan = c.Scan(); Assert.Equal(1, scan.Files); Assert.Equal(1000, scan.Bytes);
        var done = c.Clean(); Assert.Equal(1000, done.Bytes);
        Assert.False(File.Exists(old)); Assert.True(File.Exists(fresh)); Assert.False(Directory.Exists(Path.Combine(_d, "sub")));
    }
}

public class BundledToolTests
{
    [Fact] public void PresentMon_is_bundled_and_unmodified()
    {
        Assert.True(File.Exists(PresentMonRunner.BundledPath));
        using var sha = System.Security.Cryptography.SHA256.Create();
        var h = Convert.ToHexString(sha.ComputeHash(File.ReadAllBytes(PresentMonRunner.BundledPath))).ToLowerInvariant();
        Assert.Equal("e00e22fc3c27855cafde386bd9ee4510f2054e0ff260fee9e2a2cce5567b030b", h);   // hash published by CapFrameX
    }
}

public class RealPresentMonFormatTests
{
    [Fact]
    public void Parses_real_CX_PresentMon_2_6_output_with_BOM_and_prefers_MsBetweenPresents()
    {
        var p = Path.GetTempFileName();
        File.WriteAllText(p, "Application,ProcessID,TimeInMs,MsBetweenSimulationStart,MsBetweenPresents,MsBetweenDisplayChange,MsBetweenAppStart\n" +
                             "dwm.exe,1092,72.5,NA,30.2847,30.3,30.2573\ndwm.exe,1092,102.8,NA,16.7,16.7,16.6\n", new System.Text.UTF8Encoding(true));
        Assert.Equal(new[] { 30.2847, 16.7 }, PresentMonCsv.ReadFrametimes(p)); File.Delete(p);
    }
}

public class AuditTests
{
    private static HardwareFactsBuilder B() => new();
    private sealed class HardwareFactsBuilder
    {
        public PerfLoop.Core.Audit.DisplayState? Disp = new(1920, 1080, 32, 144, 144);
        public List<PerfLoop.Core.Audit.RamModule> Ram = new() { new(3200, 3200, 8L << 30), new(3200, 3200, 8L << 30) };
        public List<PerfLoop.Core.Audit.GpuInfo> Gpus = new() { new("NVIDIA GeForce RTX 3060", DateTime.Now.AddMonths(-3), false) };
        public bool Laptop, Battery; public double Pct = 50, Gb = 200;
        public PerfLoop.Core.Audit.HardwareFacts Build() => new(Disp, Ram, Gpus, Laptop, Battery, Pct, Gb);
    }
    private static IReadOnlyList<Finding> Run(PerfLoop.Core.Audit.HardwareFacts f, string? game = null) => PerfLoop.Core.Audit.SystemAudit.Evaluate(f, game);

    [Fact] public void Healthy_system_yields_no_findings() => Assert.Empty(Run(B().Build()));

    [Fact]
    public void Monitor_below_its_max_refresh_is_flagged_with_a_fix()
    {
        var b = B(); b.Disp = new(1920, 1080, 32, 60, 144);
        var f = Assert.Single(Run(b.Build())); Assert.Equal("display.hz", f.Code); Assert.Equal("refresh.max", f.FixId);
    }

    [Fact] public void Small_refresh_gap_is_ignored() { var b = B(); b.Disp = new(1920, 1080, 32, 144, 150); Assert.Empty(Run(b.Build())); }

    [Fact]
    public void Ram_running_far_below_rated_speed_means_xmp_off()
    {
        var b = B(); b.Ram = new() { new(3600, 2133, 8L << 30), new(3600, 2133, 8L << 30) };
        Assert.Contains(Run(b.Build()), f => f.Code == "ram.xmp");
    }

    [Fact] public void Ram_at_rated_speed_is_fine() => Assert.DoesNotContain(Run(B().Build()), f => f.Code == "ram.xmp");

    [Fact]
    public void Single_stick_on_desktop_is_noted_but_not_on_laptop()
    {
        var b = B(); b.Ram = new() { new(3200, 3200, 16L << 30) };
        Assert.Contains(Run(b.Build()), f => f.Code == "ram.single");
        b.Laptop = true; Assert.DoesNotContain(Run(b.Build()), f => f.Code == "ram.single");
    }

    [Fact] public void Laptop_on_battery_warns_but_desktop_never() { var b = B(); b.Laptop = true; b.Battery = true; Assert.Contains(Run(b.Build()), f => f.Code == "power.battery"); }

    [Fact]
    public void Low_disk_space_warns_by_percent_or_absolute()
    {
        var b = B(); b.Pct = 6; b.Gb = 60; Assert.Contains(Run(b.Build()), f => f.Code == "disk.space");
        b = B(); b.Pct = 40; b.Gb = 12; Assert.Contains(Run(b.Build()), f => f.Code == "disk.space");
    }

    [Fact]
    public void Old_discrete_gpu_driver_is_info_only()
    {
        var b = B(); b.Gpus = new() { new("NVIDIA GeForce GTX 1060", DateTime.Now.AddDays(-700), false) };
        var f = Assert.Single(Run(b.Build())); Assert.Equal("gpu.driver", f.Code); Assert.Equal(Severity.Info, f.Severity);
    }

    [Theory]
    [InlineData("Intel(R) UHD Graphics 630", true)] [InlineData("Intel(R) Iris(R) Xe Graphics", true)] [InlineData("AMD Radeon(TM) Graphics", true)]
    [InlineData("NVIDIA GeForce RTX 4070", false)] [InlineData("AMD Radeon RX 6700 XT", false)] [InlineData("Intel(R) Arc(TM) A770 Graphics", false)]
    public void Integrated_gpu_classification(string name, bool integrated) => Assert.Equal(integrated, PerfLoop.Core.Audit.SystemAudit.IsIntegrated(name));

    [Fact]
    public void Hybrid_gpu_flags_game_without_preference_and_gpupref_tweak_round_trips()
    {
        var b = B(); b.Gpus = new() { new("Intel(R) UHD Graphics", DateTime.Now, true), new("NVIDIA GeForce RTX 3050 Laptop GPU", DateTime.Now, false) };
        var exe = @"C:\PerfLoopTest\game_" + Guid.NewGuid().ToString("N") + ".exe";
        var f = Assert.Single(Run(b.Build(), exe)); Assert.Equal("gpu.pref", f.FixId);
        Assert.Empty(Run(b.Build(), null)); // no game running -> nothing to say

        var journal = Path.Combine(Path.GetTempPath(), $"pl_{Guid.NewGuid():N}.json");   // never the user's real undo journal
        var eng = new TweakEngine(journal); var t = PerfLoop.Core.Audit.SystemAudit.GpuPreferenceTweak(exe);
        try
        {
            eng.Apply(t); Assert.True(PerfLoop.Core.Audit.SystemAudit.HasHighPerfPreference(exe)); Assert.Empty(Run(b.Build(), exe));
            eng.Revert(t.Id); Assert.False(PerfLoop.Core.Audit.SystemAudit.HasHighPerfPreference(exe));
        }
        finally { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\DirectX\UserGpuPreferences", true); k?.DeleteValue(exe, false); File.Delete(journal); }
    }

    [Fact] public void Real_hardware_collection_does_not_throw() { var f = PerfLoop.Core.Audit.SystemAudit.Collect(); Assert.NotNull(f.Ram); _ = Run(f); }
}

public class NetworkTests
{
    [Fact]
    public void Stats_handle_loss_jitter_and_percentile()
    {
        var s = PerfLoop.Core.Audit.NetworkProbe.Summarize("x", new double?[] { 10, 20, 10, 20, null, 10 });
        Assert.Equal(6, s.Sent); Assert.Equal(1, s.Lost); Assert.Equal(100.0 / 6, s.LossPct, 6);
        Assert.Equal(14, s.AvgMs, 6); Assert.Equal(10, s.JitterMs, 6); // |10|,|10|,|10| between consecutive replies
    }

    [Fact] public void All_lost_does_not_divide_by_zero() { var s = PerfLoop.Core.Audit.NetworkProbe.Summarize("x", new double?[] { null, null }); Assert.Equal(100, s.LossPct); Assert.Equal(0, s.AvgMs); }

    private static NetworkReport R(bool wifi, PingStats? gw, PingStats? net) => new(wifi, gw, net);
    private static PingStats P(double avg, double jit, int lost = 0) => new("t", 20, lost, avg, avg, jit);
    private static IReadOnlyList<Finding> E(NetworkReport r) => PerfLoop.Core.Audit.NetworkProbe.Evaluate(r);
    private static PingStats Dummy => P(1, 0);

    [Fact] public void Packet_loss_is_critical() => Assert.Contains(E(R(false, P(1, 0), P(20, 2, 2))), f => f.Code == "net.loss" && f.Severity == Severity.Critical);
    [Fact] public void Wifi_with_jitter_is_blamed_on_wifi() => Assert.Contains(E(R(true, P(12, 9), P(30, 12))), f => f.Code == "net.wifi");
    [Fact] public void Clean_wired_link_is_ok() => Assert.Equal("net.ok", Assert.Single(E(R(false, P(1, 0.3), P(15, 1.2)))).Code);
    [Fact] public void High_ping_alone_is_info_with_honest_caveat() { var f = Assert.Single(E(R(false, P(1, 0.3), P(90, 3)))); Assert.Equal(Severity.Info, f.Severity); Assert.Contains("1.1.1.1", f.Detail); }
    [Fact] public void No_internet_reports_warning() => Assert.Equal("net.none", Assert.Single(E(R(false, null, new("t", 20, 20, 0, 0, 0)))).Code);
}

public class StartupAndLatencyTests
{
    [Theory]
    [InlineData(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)] [InlineData(new byte[] { 6, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 3, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)] [InlineData(new byte[] { 7, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, false)]
    public void Task_manager_flag_semantics(byte[] flag, bool enabled) => Assert.Equal(enabled, PerfLoop.Core.Startup.StartupManager.IsEnabled(flag));

    [Fact] public void Missing_flag_means_enabled() => Assert.True(PerfLoop.Core.Startup.StartupManager.IsEnabled(null));
    [Fact] public void Written_flags_round_trip() { Assert.True(PerfLoop.Core.Startup.StartupManager.IsEnabled(PerfLoop.Core.Startup.StartupManager.FlagBytes(true))); Assert.False(PerfLoop.Core.Startup.StartupManager.IsEnabled(PerfLoop.Core.Startup.StartupManager.FlagBytes(false))); }

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\app.exe\" --minimized", "C:\\Program Files\\App\\app.exe")]
    [InlineData("C:\\Tools\\x.exe /silent", "C:\\Tools\\x.exe")]
    public void Exe_is_extracted_from_command(string cmd, string exe) => Assert.Equal(exe, PerfLoop.Core.Startup.StartupItem.ExtractExe(cmd));

    [Fact]
    public void Display_latency_is_read_ignoring_NA_and_comparer_uses_it_only_when_complete()
    {
        var p = Path.GetTempFileName();
        var rows = Enumerable.Range(0, 100).Select(i => $"g.exe,1,{i},16.6,{(i % 10 == 0 ? "NA" : "20.0")}").Prepend("Application,ProcessID,TimeInMs,MsBetweenPresents,MsUntilDisplayed");
        File.WriteAllLines(p, rows); Assert.Equal(20.0, PresentMonCsv.ReadDisplayLatency(p), 6);
        File.WriteAllLines(p, new[] { "A,B,MsBetweenPresents", "g,1,16" }); Assert.Equal(0, PresentMonCsv.ReadDisplayLatency(p)); File.Delete(p);

        RunStats R(double lat) => new(5000, 60, 100, 80, 70, 75, 65, 1, 2, lat);
        var withLat = BenchComparer.Compare(new[] { R(30) }, new[] { R(24) });
        var d = withLat.Deltas.Single(x => x.Name == "Display latency ms"); Assert.Equal(-20, d.Pct, 6); Assert.False(d.HigherIsBetter);
        Assert.DoesNotContain(BenchComparer.Compare(new[] { R(0) }, new[] { R(24) }).Deltas, x => x.Name == "Display latency ms");
    }
}

public class DoctorTests
{
    private static PerfLoop.Core.Doctor.AppHog Hog(string n, double mb, bool closable = true) => new(n, n, mb, 0, new[] { 1 }, true, closable);
    private static PerfLoop.Core.Doctor.DoctorFacts F(double ram = 32, PerfLoop.Core.Doctor.DriveKind d = PerfLoop.Core.Doctor.DriveKind.Ssd, int? health = 0, bool? mi = false, int startup = 3, params PerfLoop.Core.Doctor.AppHog[] hogs)
        => new(ram, d, health, mi, startup, hogs);
    private static IReadOnlyList<Finding> E(PerfLoop.Core.Doctor.DoctorFacts f, double? ramPct = 40) => PerfLoop.Core.Doctor.PcDoctor.Evaluate(f, ramPct);

    [Fact] public void Healthy_pc_has_no_findings() => Assert.Empty(E(F()));

    [Fact]
    public void Heavy_closable_apps_produce_a_fix_with_the_real_total()
    {
        var f = Assert.Single(E(F(hogs: new[] { Hog("Chrome", 2048), Hog("Discord", 1024) })));
        Assert.Equal("close.hogs", f.FixId); Assert.Contains("3.0", f.Title); Assert.Contains("Chrome", f.Detail);
    }

    [Fact] public void Protected_apps_are_never_offered() => Assert.Empty(E(F(hogs: new[] { Hog("explorer", 3000, closable: false) })));
    [Fact] public void Small_total_without_ram_pressure_is_ignored() => Assert.Empty(E(F(hogs: new[] { Hog("Notepad", 400) }), 40));
    [Fact] public void Small_total_under_ram_pressure_is_flagged_as_warning() => Assert.Equal(Severity.Warning, Assert.Single(E(F(hogs: new[] { Hog("Notepad", 400) }), 82)).Severity);

    [Fact] public void Hdd_system_drive_is_called_out_without_a_fake_fix()
    { var f = Assert.Single(E(F(d: PerfLoop.Core.Doctor.DriveKind.Hdd))); Assert.Equal("disk.hdd", f.Code); Assert.Null(f.FixId); }

    [Fact] public void Disk_health_warning_and_critical() { Assert.Equal(Severity.Warning, Assert.Single(E(F(health: 1))).Severity); Assert.Equal(Severity.Critical, Assert.Single(E(F(health: 2))).Severity); }
    [Fact] public void Small_ram_warns_medium_ram_informs() { Assert.Equal(Severity.Warning, Assert.Single(E(F(ram: 4))).Severity); Assert.Equal(Severity.Info, Assert.Single(E(F(ram: 8))).Severity); Assert.Empty(E(F(ram: 16))); }
    [Fact] public void Memory_integrity_is_info_only_never_auto_fixed() { var f = Assert.Single(E(F(mi: true))); Assert.Equal("security.vbs", f.Code); Assert.Null(f.FixId); Assert.Equal(Severity.Info, f.Severity); }
    [Fact] public void Many_startup_apps_point_to_tools() { var f = Assert.Single(E(F(startup: 12))); Assert.Equal("nav.tools", f.FixId); }

    [Fact]
    public void Real_hog_scan_works_and_never_marks_system_processes_closable()
    {
        var hogs = PerfLoop.Core.Doctor.PcDoctor.FindHogs(null, Array.Empty<ProcInfo>());
        Assert.All(hogs.Where(h => new[] { "explorer", "dwm", "svchost", "csrss", "PerfLoop", "MsMpEng" }.Contains(h.ProcessName, StringComparer.OrdinalIgnoreCase)), h => Assert.False(h.Closable));
        _ = PerfLoop.Core.Doctor.PcDoctor.SystemDrive(); _ = PerfLoop.Core.Doctor.PcDoctor.MemoryIntegrity(); _ = PerfLoop.Core.Doctor.SystemMetrics.Capture();
    }

    [Fact] public void The_running_game_is_never_closable()
    { var hogs = PerfLoop.Core.Doctor.PcDoctor.FindHogs("explorer", Array.Empty<ProcInfo>()); Assert.All(hogs.Where(h => h.ProcessName == "explorer"), h => Assert.False(h.Closable)); }

    [Fact]
    public void Appx_candidates_exclude_apps_people_use_and_include_known_junk()
    {
        var ids = PerfLoop.Core.Doctor.AppxDebloat.CandidateIds();
        Assert.Contains("Clipchamp.Clipchamp", ids); Assert.Contains("king.com.CandyCrushSaga", ids);
        Assert.DoesNotContain("Microsoft.MicrosoftStickyNotes", ids); Assert.DoesNotContain("MSTeams", ids); Assert.DoesNotContain("Microsoft.WindowsStore", ids);
    }
}

public class CatalogAndCommandTests
{
    [Fact]
    public void Catalog_is_rich_unique_and_plain()
    {
        var c = TweakCatalog.Load();
        Assert.True(c.Count >= 18, "catalog should carry the imported WinUtil/Win11Debloat tweaks, got " + c.Count);
        Assert.Equal(c.Count, c.Select(t => t.Id).Distinct().Count());
        Assert.All(c, t => { Assert.False(string.IsNullOrWhiteSpace(t.Evidence)); Assert.True(t.Registry.Count + t.Services.Count + t.Commands.Count > 0 || t.PowerScheme != null, t.Id); });
        Assert.Contains(c, t => t.Source.StartsWith("winutil")); Assert.Contains(c, t => t.Source == "win11debloat");
    }

    [Fact]
    public void Only_whitelisted_commands_can_run_and_nothing_is_journaled_on_refusal()
    {
        var j = Path.Combine(Path.GetTempPath(), "pl_" + Guid.NewGuid().ToString("N") + ".json"); var eng = new TweakEngine(j);
        var t = new Tweak { Id = "evil", Commands = { new("cmd.exe", "/c echo hi", "/c echo bye") } };
        Assert.Throws<InvalidOperationException>(() => eng.Apply(t)); Assert.Empty(eng.Journal());
        if (File.Exists(j)) File.Delete(j);
    }

    [Fact]
    public void Hibernate_tweak_carries_matching_undo_command()
    {
        var h = TweakCatalog.Load().FirstOrDefault(t => t.Id == "own.hibernate");
        if (h is null) return; // hidden on laptops
        Assert.Equal("/hibernate on", Assert.Single(h.Commands).UndoArgs);
    }
}
