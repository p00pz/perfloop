using System.Globalization;
using System.Text.Json;

namespace PerfLoop.Core;

/// <summary>
/// Tiny localization layer. The Arabic source text is the key: <c>Loc.T("نص عربي")</c> returns it as is in Arabic
/// and the matching English text otherwise. Language = the user's choice in Tools, else the Windows display language.
/// </summary>
public static class Loc
{
    /// <summary>Folder shared with the journal and the log.</summary>
    public static string DataDir { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PerfLoop");
    public static string SettingsPath => SettingsPathOverride ?? Path.Combine(DataDir, "settings.json");
    /// <summary>Tests point this at a temp file.</summary>
    public static string? SettingsPathOverride;

    private static string _lang = Detect();
    /// <summary>"ar" or "en".</summary>
    public static string Lang { get => _lang; set => _lang = value == "ar" ? "ar" : "en"; }
    /// <summary>True when the app text is Arabic (a language choice, independent of layout direction).</summary>
    public static bool IsArabic => _lang == "ar";

    /// <summary>Layout direction follows the DEVICE (Windows display language), not the app language: Arabic Windows = right-to-left, otherwise left-to-right.</summary>
    public static bool LayoutRtl { get; set; } = DetectLayoutRtl();
    private static bool DetectLayoutRtl()
    {
        var env = Environment.GetEnvironmentVariable("PERFLOOP_DIR");
        if (env is "rtl" or "ltr") return env == "rtl";
        return CultureInfo.CurrentUICulture.TextInfo.IsRightToLeft;
    }

    /// <summary>The saved choice: "auto" (follow Windows), "ar" or "en".</summary>
    public static string Preference
    {
        get
        {
            try
            {
                if (File.Exists(SettingsPath))
                {
                    using var d = JsonDocument.Parse(File.ReadAllText(SettingsPath));
                    if (d.RootElement.TryGetProperty("language", out var v) && v.GetString() is "ar" or "en") return v.GetString()!;
                }
            }
            catch { /* a broken settings file just means "auto" */ }
            return "auto";
        }
    }

    public static void SavePreference(string pref)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!); File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new { language = pref })); }
        catch { /* not fatal */ }
    }

    public static string Detect()
    {
        var env = Environment.GetEnvironmentVariable("PERFLOOP_LANG");
        if (env is "ar" or "en") return env;
        var p = Preference;
        if (p is "ar" or "en") return p;
        return FromWindows();
    }

    /// <summary>Arabic only when Windows itself is displayed in Arabic; everything else gets English.</summary>
    public static string FromWindows() => CultureInfo.CurrentUICulture.TwoLetterISOLanguageName.Equals("ar", StringComparison.OrdinalIgnoreCase) ? "ar" : "en";

    [return: System.Diagnostics.CodeAnalysis.NotNullIfNotNull("ar")]
    public static string? T(string? ar) => ar is null || _lang == "ar" ? ar : English.Map.TryGetValue(ar, out var en) ? en : ar;

    public static string F(string pattern, params object?[] args) => string.Format(CultureInfo.CurrentCulture, T(pattern)!, args);
}
