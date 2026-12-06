using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using PerfLoop.Core;

namespace PerfLoop.Core.Doctor;

public sealed record InstalledApp(string Id, string Friendly, string FullName);

/// <summary>
/// Removes pre-installed promo/junk apps. The candidate list is Win11Debloat's "safe" tier (MIT) minus apps people commonly use
/// (Sticky Notes, Alarms, Teams, Spotify...). Removal is per-user and the apps can be re-installed from the Microsoft Store.
/// </summary>
public static class AppxDebloat
{
    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Clipchamp.Clipchamp"] = Loc.T("Clipchamp (محرر فيديو)"), ["Microsoft.BingNews"] = Loc.T("الأخبار"), ["Microsoft.BingWeather"] = Loc.T("الطقس"), ["Microsoft.BingFinance"] = Loc.T("المال"), ["Microsoft.BingSports"] = Loc.T("الرياضة"),
        ["Microsoft.BingTranslator"] = Loc.T("مترجم Bing"), ["Microsoft.BingTravel"] = Loc.T("السفر"), ["Microsoft.BingFoodAndDrink"] = Loc.T("الطعام"), ["Microsoft.BingHealthAndFitness"] = Loc.T("الصحة واللياقة"),
        ["Microsoft.GetStarted"] = Loc.T("ابدأ (نصائح ويندوز)"), ["Microsoft.Getstarted"] = Loc.T("ابدأ (نصائح ويندوز)"), ["Microsoft.MicrosoftSolitaireCollection"] = Loc.T("ألعاب Solitaire"), ["Microsoft.WindowsFeedbackHub"] = Loc.T("مركز الملاحظات"),
        ["Microsoft.MicrosoftOfficeHub"] = Loc.T("Office (إعلان)"), ["Microsoft.SkypeApp"] = "Skype", ["Microsoft.3DBuilder"] = "3D Builder", ["Microsoft.Microsoft3DViewer"] = Loc.T("عارض 3D"), ["Microsoft.Print3D"] = "Print 3D",
        ["Microsoft.MixedReality.Portal"] = Loc.T("الواقع المختلط"), ["Microsoft.ZuneVideo"] = Loc.T("أفلام وتلفزيون"), ["Microsoft.XboxApp"] = "Xbox Console Companion", ["Microsoft.MicrosoftJournal"] = "Journal",
        ["king.com.CandyCrushSaga"] = "Candy Crush", ["king.com.CandyCrushSodaSaga"] = "Candy Crush Soda", ["BytedancePte.Ltd.TikTok"] = "TikTok", ["Facebook.Instagram"] = "Instagram", ["FACEBOOK.FACEBOOK"] = "Facebook",
        ["4DF9E0F8.Netflix"] = "Netflix", ["Amazon.com.Amazon"] = "Amazon", ["AmazonVideo.PrimeVideo"] = "Prime Video", ["LinkedInforWindows"] = "LinkedIn", ["Disney.37853FC22B2CE"] = "Disney+",
    };

    public static IReadOnlyList<string> CandidateIds()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("appx.safe.json")!;
        return JsonSerializer.Deserialize<List<string>>(s)!;
    }

    public static string FriendlyName(string id) => Names.TryGetValue(id, out var n) ? n : id.Replace("Microsoft.", "").Replace("king.com.", "");

    public static async Task<List<InstalledApp>> ListInstalledAsync()
    {
        var cand = CandidateIds().ToHashSet(StringComparer.OrdinalIgnoreCase);
        var (_, o) = await Task.Run(() => Ps("Get-AppxPackage | ForEach-Object { $_.Name + '|' + $_.PackageFullName }"));
        var res = new List<InstalledApp>();
        foreach (var line in o.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var p = line.Trim().Split('|'); if (p.Length != 2) continue;
            if (cand.Contains(p[0])) res.Add(new InstalledApp(p[0], FriendlyName(p[0]), p[1]));
        }
        return res.OrderBy(a => a.Friendly).ToList();
    }

    public static async Task<int> RemoveAsync(IEnumerable<InstalledApp> apps)
    {
        int ok = 0;
        foreach (var a in apps)
        {
            if (!a.FullName.All(c => char.IsLetterOrDigit(c) || c is '.' or '_' or '~' or '-')) continue; // paranoia: never put odd text in a command
            var (code, _) = await Task.Run(() => Ps($"Remove-AppxPackage -Package '{a.FullName}' -ErrorAction Stop"));
            if (code == 0) ok++;
        }
        return ok;
    }

    private static (int, string) Ps(string cmd)
    {
        var psi = new ProcessStartInfo("powershell.exe", $"-NoProfile -NonInteractive -Command \"{cmd.Replace("\"", "\\\"")}\"") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!; var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd(); p.WaitForExit(); return (p.ExitCode, o);
    }
}
