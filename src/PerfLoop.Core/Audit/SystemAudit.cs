using System.Management;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.Core.Audit;

public sealed record RamModule(int RatedMHz, int ConfiguredMHz, long CapacityBytes);
public sealed record GpuInfo(string Name, DateTime? DriverDate, bool Integrated);

/// <summary>Everything the audit rules need. Collected once (WMI is slow); rules are pure and unit-tested.</summary>
public sealed record HardwareFacts(
    DisplayState? Display, IReadOnlyList<RamModule> Ram, IReadOnlyList<GpuInfo> Gpus,
    bool IsLaptop, bool OnBattery, double SystemDriveFreePct, double SystemDriveFreeGb);

public static class SystemAudit
{
    public static HardwareFacts Collect()
    {
        var ram = new List<RamModule>(); var gpus = new List<GpuInfo>();
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Speed, ConfiguredClockSpeed, Capacity FROM Win32_PhysicalMemory");
            foreach (ManagementObject m in s.Get())
                ram.Add(new RamModule(Convert.ToInt32(m["Speed"] ?? 0), Convert.ToInt32(m["ConfiguredClockSpeed"] ?? 0), Convert.ToInt64(m["Capacity"] ?? 0L)));
        }
        catch { }
        try
        {
            using var s = new ManagementObjectSearcher("SELECT Name, DriverDate FROM Win32_VideoController");
            foreach (ManagementObject m in s.Get())
            {
                var name = m["Name"]?.ToString() ?? ""; if (IsVirtualAdapter(name)) continue;
                DateTime? dd = null; try { if (m["DriverDate"] is string ds) dd = ManagementDateTimeConverter.ToDateTime(ds); } catch { }
                gpus.Add(new GpuInfo(name, dd, IsIntegrated(name)));
            }
        }
        catch { }
        double pct = 100, gb = 999;
        try { var d = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory)!); pct = 100.0 * d.AvailableFreeSpace / d.TotalSize; gb = d.AvailableFreeSpace / 1073741824.0; } catch { }
        return new HardwareFacts(DisplayControl.Read(), ram, gpus, SystemFacts.IsLaptop, SystemFacts.OnBattery, pct, gb);
    }

    public static bool IsVirtualAdapter(string n) => Regex.IsMatch(n, "Microsoft Basic|Remote|Virtual|Parsec|Meta |Oculus|Citrix|VMware|Hyper-V|Mirage|Idd", RegexOptions.IgnoreCase);
    public static bool IsIntegrated(string n) => Regex.IsMatch(n, @"Intel.*(UHD|Iris|HD Graphics|Xe Graphics)|AMD Radeon\(TM\) Graphics|Radeon\(TM\) (Vega|[0-9]{3}M?) Graphics|Radeon Graphics$", RegexOptions.IgnoreCase) && !Regex.IsMatch(n, @"Arc|RX \d", RegexOptions.IgnoreCase);

    private const string PrefKey = @"Software\Microsoft\DirectX\UserGpuPreferences";
    public static bool HasHighPerfPreference(string exePath)
    {
        using var k = Registry.CurrentUser.OpenSubKey(PrefKey);
        return (k?.GetValue(exePath) as string)?.Contains("GpuPreference=2", StringComparison.OrdinalIgnoreCase) == true;
    }

    /// <summary>The same registry value Windows' "Graphics settings" page writes (documented by community sources; revertible through the journal).</summary>
    public static Tweak GpuPreferenceTweak(string exePath) => new()
    {
        Id = "gpupref:" + exePath, Name = Loc.T("تشغيل اللعبة على كرت الشاشة القوي: ") + Path.GetFileName(exePath),
        Description = Loc.T("يخلي ويندوز يشغّل هذه اللعبة على كرت الشاشة المنفصل بدل المدمج."),
        Evidence = Loc.T("على اللابتوبات ذات الكرتين، تشغيل اللعبة على الكرت المدمج بالخطأ سبب شائع جداً لفريمات متدنية. يلزم إعادة تشغيل اللعبة."),
        Risk = Risk.Low, Impact = Impact.Situational, Tags = new[] { "gpu" },
        Registry = { new("HKCU:\\" + PrefKey, exePath, "String", "GpuPreference=2;") },
    };

    public static IReadOnlyList<Finding> Evaluate(HardwareFacts f, string? activeGamePath = null, DateTime? now = null)
    {
        var o = new List<Finding>(); var today = now ?? DateTime.Now;

        if (f.Display is { } d && d.MaxHz >= d.CurrentHz * 1.1 && d.MaxHz - d.CurrentHz >= 10)
            o.Add(new("display.hz", Severity.Warning, Loc.F("شاشتك تعرض {0} صورة بالثانية وهي تقدر {1}", d.CurrentHz, d.MaxHz),
                Loc.T("حتى لو جهازك يطلع فريمات أكثر، الشاشة ما تعرض إلا بقدر ترددها — وهذا من أكثر أسباب الإحساس بالبطء. التعديل مجاني وفوري وتقدر ترجّعه."),
                Array.Empty<string>(), "refresh.max", Loc.F("اضبطها على {0}", d.MaxHz)));

        var mods = f.Ram.Where(r => r.RatedMHz > 0 && r.ConfiguredMHz > 0).ToList();
        if (mods.Count > 0 && mods.All(r => r.ConfiguredMHz <= r.RatedMHz * 0.85))
            o.Add(new("ram.xmp", Severity.Warning, Loc.F("رامك تشتغل أبطأ من سرعتها الحقيقية ({0} بدل {1})", mods.Max(r => r.ConfiguredMHz), mods.Max(r => r.RatedMHz)),
                Loc.T("غالباً خيار في البيوس اسمه XMP (أو DOCP/EXPO) مطفأ. تشغيله يخلي الرام تشتغل بسرعتها المكتوبة وهذا يفرق خصوصاً مع معالجات Ryzen. تفعّله من البيوس (وقت تشغيل الجهاز اضغط Del أو F2)، والتطبيق ما يقدر يغيّره."), Array.Empty<string>()));
        if (f.Ram.Count == 1 && !f.IsLaptop)
            o.Add(new("ram.single", Severity.Info, Loc.T("رامك شريحة واحدة"), Loc.T("لو تركّب شريحة ثانية مطابقة في الفتحة الصحيحة، تتضاعف سرعة نقل البيانات للذاكرة، وفرقها واضح في الألعاب وفي الكروت المدمجة."), Array.Empty<string>()));

        if (f.IsLaptop && f.OnBattery)
            o.Add(new("power.battery", Severity.Warning, Loc.T("اللابتوب شغّال على البطارية"), Loc.T("ويندوز يبطّئ المعالج والكرت كثيراً على البطارية. وصّل الشاحن قبل اللعب."), Array.Empty<string>()));

        var integrated = f.Gpus.Count(g => g.Integrated); var discrete = f.Gpus.Count(g => !g.Integrated);
        if (integrated > 0 && discrete > 0 && activeGamePath is not null && !HasHighPerfPreference(activeGamePath))
            o.Add(new("gpu.hybrid", Severity.Warning, Loc.T("اللعبة ممكن تشتغل على الكرت الضعيف"), Loc.T("جهازك فيه كرتين: ضعيف ومدمج، وقوي. لو اختار ويندوز الضعيف للعبة تنزل الفريمات كثير. نثبّت لها الكرت القوي."),
                Array.Empty<string>(), "gpu.pref", Loc.T("شغّلها على الكرت القوي")));

        var dgpu = f.Gpus.Where(g => !g.Integrated && g.DriverDate is not null).OrderBy(g => g.DriverDate).FirstOrDefault();
        if (dgpu?.DriverDate is { } dt && (today - dt).TotalDays > 540)
            o.Add(new("gpu.driver", Severity.Info, Loc.F("برنامج تشغيل كرت الشاشة (التعريف) قديم — {0:yyyy-MM}", dt), Loc.T("الألعاب الجديدة تتحسّن لأحدث تعريف. حمّله مجاناً من موقع الشركة (NVIDIA أو AMD أو Intel)."), Array.Empty<string>()));

        if (f.SystemDriveFreePct < 10 || f.SystemDriveFreeGb < 20)
            o.Add(new("disk.space", Severity.Warning, Loc.F("قرص ويندوز شبه ممتلئ (باقي {0:F0} GB)", f.SystemDriveFreeGb), Loc.T("ويندوز يحتاج مساحة فاضية للشغل. لما يمتلئ القرص يتقطع الجهاز وتبطؤ الألعاب في التحميل."), Array.Empty<string>()));
        return o;
    }
}
