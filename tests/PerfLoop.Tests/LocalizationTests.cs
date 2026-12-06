using System.Text.RegularExpressions;
using PerfLoop.Core;
using PerfLoop.Core.Doctor;
using PerfLoop.Core.Tweaks;
using Xunit;

namespace PerfLoop.Tests;

[Collection("loc")]
public class LocalizationTests
{
    private static readonly Regex Arabic = new(@"[\u0600-\u06FF]");
    private static readonly Regex Hole = new(@"\{\d+(?::[^}]*)?\}");

    [Fact]
    public void English_text_contains_no_arabic_and_keeps_every_placeholder()
    {
        foreach (var (ar, en) in English.Map)
        {
            if (ar == "العربية") continue; // the language's own name stays in its own script
            Assert.False(Arabic.IsMatch(en), $"English text still has Arabic: {en}");
            Assert.Equal(Hole.Matches(ar).Select(m => m.Value).OrderBy(x => x), Hole.Matches(en).Select(m => m.Value).OrderBy(x => x));
        }
    }

    [Fact]
    public void Arabic_returns_the_source_and_english_returns_the_translation()
    {
        var was = Loc.Lang;
        try
        {
            Loc.Lang = "ar"; Assert.Equal("أصلح جهازي", Loc.T("أصلح جهازي")); Assert.True(Loc.IsArabic);
            Loc.Lang = "en"; Assert.Equal("Fix my PC", Loc.T("أصلح جهازي")); Assert.False(Loc.IsArabic);
            Assert.Equal("3 غير موجود", Loc.F("{0} غير موجود", 3)); // text without a translation falls back to the source and never throws
            Assert.Equal("Applied 2 of 4 — some failed", Loc.F("طُبّق {0} من {1} — بعضها فشل", 2, 4));
        }
        finally { Loc.Lang = was; }
    }

    [Fact]
    public void The_whole_tweak_catalog_reads_in_english()
    {
        var was = Loc.Lang;
        try
        {
            Loc.Lang = "en";
            foreach (var t in TweakCatalog.Load())
                foreach (var text in new[] { t.Name, t.Description, t.Evidence, t.Note })
                    Assert.False(text is not null && Arabic.IsMatch(text), $"{t.Id} still has Arabic: {text}");
        }
        finally { Loc.Lang = was; }
    }

    [Fact]
    public void Every_tweak_explains_how_it_works_and_never_names_a_source()
    {
        var was = Loc.Lang;
        try
        {
            foreach (var lang in new[] { "ar", "en" })
            {
                Loc.Lang = lang;
                foreach (var t in TweakCatalog.Load())
                {
                    Assert.True(t.How.Length > 20, $"{t.Id} has no 'how it works' text ({lang})");
                    foreach (var text in new[] { t.Name, t.Description, t.Evidence, t.Note, t.How })
                        Assert.DoesNotMatch(new Regex("winutil|win11debloat|titus|raphire", RegexOptions.IgnoreCase), text ?? "");
                }
            }
        }
        finally { Loc.Lang = was; }
    }

    [Fact]
    public void Saved_result_round_trips()
    {
        var path = Path.Combine(Path.GetTempPath(), "perfloop-test-" + Guid.NewGuid().ToString("N") + ".json");
        var old = ResultStore.PathOverride;
        try
        {
            ResultStore.PathOverride = path;
            Assert.Null(ResultStore.Load());
            var r = new SavedResult(new DateTime(2026, 1, 2, 3, 4, 5), new List<string> { "a", "b" }, 9400, 7600, 214, 191);
            ResultStore.Save(r);
            var back = ResultStore.Load()!;
            Assert.Equal(r.At, back.At); Assert.Equal(r.Lines, back.Lines);
            Assert.Equal(9400, back.RamBeforeMb); Assert.Equal(191, back.ProcsAfter);
        }
        finally { ResultStore.PathOverride = old; if (File.Exists(path)) File.Delete(path); }
    }

    [Fact]
    public void Preference_is_saved_and_a_broken_file_means_auto()
    {
        var path = Path.Combine(Path.GetTempPath(), "perfloop-set-" + Guid.NewGuid().ToString("N") + ".json");
        var old = Loc.SettingsPathOverride;
        try
        {
            Loc.SettingsPathOverride = path;
            Assert.Equal("auto", Loc.Preference);
            Loc.SavePreference("ar"); Assert.Equal("ar", Loc.Preference);
            File.WriteAllText(path, "{ not json"); Assert.Equal("auto", Loc.Preference);
        }
        finally { Loc.SettingsPathOverride = old; if (File.Exists(path)) File.Delete(path); }
    }
}
