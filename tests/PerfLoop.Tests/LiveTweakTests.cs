using System.Text;
using Microsoft.Win32;
using PerfLoop.Core.Tweaks;
using Xunit;

namespace PerfLoop.Tests;

/// <summary>
/// Real-machine proof, NOT part of the normal run (it really changes Windows settings for a moment, so it needs an elevated shell):
///   set PERFLOOP_LIVE=1 and run `dotnet test --filter Live`.
/// For every tweak in the catalog: apply it, read Windows back to prove the change landed, revert it, and prove the system is byte-for-byte as before.
/// </summary>
public class LiveTweakTests
{
    private static string Snapshot(Tweak t)
    {
        var sb = new StringBuilder();
        foreach (var r in t.Registry)
        {
            var (hive, sub) = TweakEngine.SplitPath(r.Path);
            using var k = hive.OpenSubKey(sub);
            var v = k?.GetValue(r.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
            sb.AppendLine($"reg {r.Path}\\{r.Name} = {(v is null ? "<missing>" : k!.GetValueKind(r.Name) + ":" + (v is byte[] b ? Convert.ToBase64String(b) : v))}");
        }
        foreach (var s in t.Services) sb.AppendLine($"svc {s.Name} = {TweakEngine.ReadStartup(s.Name) ?? "<none>"}");
        if (t.PowerScheme is not null || t.Commands.Count > 0) sb.AppendLine($"plan {TweakEngine.ActivePowerScheme()}");
        if (t.Id == "own.hibernate") sb.AppendLine($"hiberfil {File.Exists(@"C:\hiberfil.sys")}");
        return sb.ToString();
    }

    private sealed record Raw(string Path, string Name, bool Exists, RegistryValueKind Kind, object? Value);

    private static List<Raw> CaptureRaw(Tweak t) => t.Registry.Select(r =>
    {
        var (hive, sub) = TweakEngine.SplitPath(r.Path);
        using var k = hive.OpenSubKey(sub);
        var v = k?.GetValue(r.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        return new Raw(r.Path, r.Name, v is not null, v is null ? RegistryValueKind.None : k!.GetValueKind(r.Name), v);
    }).ToList();

    private static void RestoreRaw(IEnumerable<Raw> raws)
    {
        foreach (var r in raws)
        {
            var (hive, sub) = TweakEngine.SplitPath(r.Path);
            if (!r.Exists) { using var k = hive.OpenSubKey(sub, true); k?.DeleteValue(r.Name, false); }
            else { using var k = hive.CreateSubKey(sub, true); k.SetValue(r.Name, r.Value!, r.Kind); }
        }
    }

    /// <summary>When the system is ALREADY in the tweak's state, put it back to "not applied" first so we really observe a change; the original is restored afterwards.</summary>
    private static void Prime(Tweak t)
    {
        if (t.Id == "win.mouseaccel")
        {   // Windows always has these three values; its defaults = pointer acceleration ON
            using var m = Registry.CurrentUser.CreateSubKey(@"Control Panel\Mouse", true);
            m.SetValue("MouseSpeed", "1"); m.SetValue("MouseThreshold1", "6"); m.SetValue("MouseThreshold2", "10");
            SystemFacts.ApplyMouseSettingsNow();
        }
        else foreach (var r in t.Registry)
        {
            var (hive, sub) = TweakEngine.SplitPath(r.Path);
            using var k = hive.OpenSubKey(sub, true); k?.DeleteValue(r.Name, false);
        }
        foreach (var s in t.Services) if (TweakEngine.ReadStartup(s.Name) is not null) TweakEngine.SetStartup(s.Name, "Automatic");
        if (t.PowerScheme is not null) System.Diagnostics.Process.Start("powercfg.exe", "/setactive 381b4222-f694-41f0-9685-ff5bb260df2e")!.WaitForExit();
        if (t.Id == "own.hibernate") System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powercfg.exe", "/hibernate on") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
    }

    [Fact]
    public void Live_every_catalog_tweak_applies_verifies_and_reverts_exactly()
    {
        if (Environment.GetEnvironmentVariable("PERFLOOP_LIVE") != "1") return;
        var journal = Path.Combine(Path.GetTempPath(), $"pl_live_{Guid.NewGuid():N}.json");
        var engine = new TweakEngine(journal);
        var report = new StringBuilder(); var failures = new List<string>();
        try
        {
            foreach (var t in TweakCatalog.Load())
            {
                var wasApplied = engine.IsApplied(t);
                var raw = CaptureRaw(t); var svcBefore = t.Services.Select(x => (x.Name, TweakEngine.ReadStartup(x.Name))).ToList(); var planBefore = TweakEngine.ActivePowerScheme();
                var originalSnapshot = Snapshot(t);
                if (wasApplied) Prime(t);
                var before = Snapshot(t);
                string status;
                try
                {
                    engine.Apply(t);
                    var during = Snapshot(t);
                    var applied = engine.IsApplied(t);
                    var hiberGone = t.Id != "own.hibernate" || !File.Exists(@"C:\hiberfil.sys");
                    engine.Revert(t.Id);
                    var after = Snapshot(t);
                    status = $"{(applied ? "APPLIED" : "NOT-APPLIED")} hiberOk={hiberGone} restoredExactly={after == before} backToOriginal={Snapshot(t) == originalSnapshot} changedSomething={during != before} wasAlreadyApplied={wasApplied}";
                    if (!applied || !hiberGone || after != before) failures.Add(t.Id + ": " + status + "\nBEFORE\n" + before + "DURING\n" + during + "AFTER\n" + after);
                }
                catch (Exception ex) { status = "ERROR " + ex.Message; failures.Add(t.Id + ": " + status); try { engine.Revert(t.Id); } catch { } }
                finally
                {
                    if (wasApplied)
                    {   // give the machine back exactly as we found it
                        RestoreRaw(raw);
                        if (t.Id == "win.mouseaccel") SystemFacts.ApplyMouseSettingsNow();
                        foreach (var (n, st) in svcBefore) if (st is not null) TweakEngine.SetStartup(n, st);
                        if (t.Id == "own.hibernate") System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powercfg.exe", "/hibernate off") { CreateNoWindow = true, UseShellExecute = false })!.WaitForExit();
                        if (planBefore is not null && TweakEngine.ActivePowerScheme() != planBefore) System.Diagnostics.Process.Start("powercfg.exe", "/setactive " + planBefore)!.WaitForExit();
                    }
                }
                report.AppendLine($"{t.Id,-22} {status}");
            }
        }
        finally { File.WriteAllText(Path.Combine(Path.GetTempPath(), "perfloop-live-report.txt"), report.ToString()); if (File.Exists(journal)) File.Delete(journal); }
        Assert.True(failures.Count == 0, string.Join("\n---\n", failures));
    }
}
