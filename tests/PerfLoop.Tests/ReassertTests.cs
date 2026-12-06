using Microsoft.Win32;
using PerfLoop.Core.Tweaks;
using Xunit;

namespace PerfLoop.Tests;

public class ReassertTests : IDisposable
{
    private const string Key = @"Software\PerfLoopTest_reassert";
    private readonly string _journal = Path.Combine(Path.GetTempPath(), $"pl_{Guid.NewGuid():N}.json");
    public ReassertTests() => Registry.CurrentUser.DeleteSubKeyTree(Key, false);
    public void Dispose() { Registry.CurrentUser.DeleteSubKeyTree(Key, false); File.Delete(_journal); }

    private static Tweak T() => new() { Id = "t.reassert", Name = "t", Registry = { new("HKCU:\\" + Key, "V", "DWord", "7") } };

    [Fact]
    public void A_setting_Windows_changed_back_is_applied_again_and_undo_still_restores_the_original()
    {
        using (var k = Registry.CurrentUser.CreateSubKey(Key)) k.SetValue("V", 3, RegistryValueKind.DWord);
        var e = new TweakEngine(_journal); var t = T();
        e.Apply(t); Assert.True(e.IsApplied(t));
        using (var k = Registry.CurrentUser.OpenSubKey(Key, true)!) k.SetValue("V", 99, RegistryValueKind.DWord); // an update resets it
        Assert.False(e.IsApplied(t));
        Assert.True(e.Reassert(t)); Assert.True(e.IsApplied(t));
        e.Revert(t.Id);
        using var k2 = Registry.CurrentUser.OpenSubKey(Key)!; Assert.Equal(3, k2.GetValue("V"));
    }

    [Fact] public void Reassert_does_nothing_for_a_tweak_we_never_applied() => Assert.False(new TweakEngine(_journal).Reassert(T()));

    [Fact]
    public void Catalog_privacy_values_point_the_right_way()
    {
        var all = TweakCatalog.Load();
        var act = all.Single(x => x.Id == "win.activity");
        Assert.Equal("0", act.Registry.Single(r => r.Name == "EnableActivityFeed").Value);   // 0 = Activity Feed OFF
        Assert.DoesNotContain(all.SelectMany(x => x.Services), s => s.Name == "SharedAccess"); // would break Mobile Hotspot
    }
}
