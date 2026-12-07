using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Sensors;
using PerfLoop.Core.Tweaks;
using Xunit;

namespace PerfLoop.Tests;

/// <summary>
/// The app labels some tweaks "unproven" and tells the user to measure first. The one-click doctor must not apply them behind that label.
/// </summary>
public class UnprovenTweaksAreNeverAutoAppliedTests
{
    private static Tweak T(string id, Impact impact, Profile min) =>
        new() { Id = id, Name = id, Impact = impact, MinProfile = min, Risk = Risk.Low, Registry = { new(@"HKCU:\Software\PerfLoopTest_plan", "V", "DWord", "1") } };

    private static Finding Recommends(string id) => new("f", Severity.Info, "title", "detail", new[] { id });

    [Fact]
    public void A_finding_cannot_pull_in_an_unproven_tweak_above_the_chosen_profile()
    {
        var t = T("x.unproven", Impact.Unproven, Profile.Extreme);
        Assert.Empty(Planner.Plan(new[] { t }, new[] { Recommends(t.Id) }, Profile.Gaming, _ => false));
        Assert.Single(Planner.Plan(new[] { t }, new[] { Recommends(t.Id) }, Profile.Extreme, _ => false));   // the user picked "maximum": now it is theirs to opt into
    }

    [Fact]
    public void A_finding_still_pulls_in_a_tweak_that_has_real_evidence()
    {
        var t = T("x.situational", Impact.Situational, Profile.Extreme);
        Assert.Single(Planner.Plan(new[] { t }, new[] { Recommends(t.Id) }, Profile.Gaming, _ => false));
    }

    private static SystemSnapshot Snap(string? plan, double? gpuLoad = 50, double? cpuMax = 40) =>
        new(50, 30, cpuMax, 4000, 60, 60, gpuLoad, 1800, 40, 40, 5, plan, Array.Empty<ProcInfo>(), "game");

    [Fact]
    public void The_default_balanced_power_plan_does_not_make_the_doctor_switch_to_high_performance()
    {
        var findings = DiagnosticEngine.Diagnose(Snap(TweakCatalog.Balanced));
        Assert.Contains(findings, f => f.Code == "power.balanced");                       // we still tell the user
        var plan = Planner.Plan(TweakCatalog.Load(), findings, Profile.Gaming, _ => false);
        Assert.DoesNotContain(plan, p => p.Tweak.Id == "own.highperf");
        Assert.DoesNotContain(plan, p => p.Tweak.Impact == Impact.Unproven);
    }

    [Fact]
    public void A_cpu_bound_game_does_not_make_the_doctor_apply_unproven_cpu_tweaks()
    {
        var findings = DiagnosticEngine.Diagnose(Snap(TweakCatalog.HighPerformance, gpuLoad: 60, cpuMax: 97));
        Assert.Contains(findings, f => f.Code == "bound.cpu");
        var plan = Planner.Plan(TweakCatalog.Load(), findings, Profile.Gaming, _ => false);
        Assert.DoesNotContain(plan, p => p.Tweak.Impact == Impact.Unproven);
    }

    [Fact]
    public void Every_unproven_tweak_in_the_catalog_needs_the_maximum_profile()
        => Assert.All(TweakCatalog.Load().Where(t => t.Impact == Impact.Unproven), t => Assert.Equal(Profile.Extreme, t.MinProfile));
}

public class ClosingProgramsNeverEndsTheGameTests
{
    [Fact]
    public void Launchers_are_not_offered_while_a_game_is_open_but_other_tray_apps_still_are()
    {
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("Steam", hasWindow: false, isGame: false, gameOpen: true));
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("steamwebhelper", true, false, true));
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("Battle.net", true, false, true));
        Assert.True(PerfLoop.Core.Doctor.PcDoctor.IsClosable("Steam", false, false, gameOpen: false));      // no game open: the launcher is just a heavy app
        Assert.True(PerfLoop.Core.Doctor.PcDoctor.IsClosable("Discord", false, false, gameOpen: true));
    }

    [Fact]
    public void The_game_windows_and_security_software_are_never_offered()
    {
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("SomeGame", true, isGame: true, gameOpen: true));
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("explorer", true, false, false));
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("MsMpEng", true, false, false));
        Assert.False(PerfLoop.Core.Doctor.PcDoctor.IsClosable("background-service", hasWindow: false, false, false));   // no window and not a known tray app: nothing safe to ask
    }
}

public class CatalogOnlyOffersWhatWindowsHasTests
{
    private const int Win10 = 19045, Win11_22H2 = 22621;

    [Fact]
    public void End_task_is_not_offered_on_Windows_10_where_the_setting_does_not_exist()
    {
        Assert.DoesNotContain(TweakCatalog.Load(Win10), t => t.Id == "win.endtask");
        Assert.Contains(TweakCatalog.Load(Win11_22H2), t => t.Id == "win.endtask");
        Assert.Contains(TweakCatalog.Load(Win10), t => t.Id == "win.gamemode");   // everything else is still there
    }

    [Fact]
    public void Hidden_tweaks_are_still_nameable_so_an_old_undo_entry_never_shows_a_raw_id()
        => Assert.Contains(TweakCatalog.LoadAll(), t => t.Id == "win.endtask");
}

public class PowerPlanFindingTests
{
    [Fact]
    public void The_balanced_plan_note_informs_but_does_not_recommend_an_automatic_change()
    {
        var snap = new SystemSnapshot(50, 30, 40, 4000, 60, 60, 50, 1800, 40, 40, 5, TweakCatalog.Balanced, Array.Empty<ProcInfo>(), "game");
        var f = DiagnosticEngine.Diagnose(snap).Single(x => x.Code == "power.balanced");
        Assert.Empty(f.RecommendedTweaks);
        Assert.Equal(100, HealthScore.Compute(new[] { f }, 0).Score);   // the default plan must not cost health points we cannot fix
    }
}
