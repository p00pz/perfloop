using System.Reflection;
using System.Text.Json;
using PerfLoop.Core;

namespace PerfLoop.Core.Tweaks;

public static class TweakCatalog
{
    public const string HighPerformance = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c";
    public const string Balanced = "381b4222-f694-41f0-9685-ff5bb260df2e";

    private sealed class Dto
    {
        public string id { get; set; } = ""; public string source { get; set; } = "";
        public string name { get; set; } = ""; public string description { get; set; } = "";
        public string risk { get; set; } = "low"; public string minProfile { get; set; } = "safe";
        public string[] tags { get; set; } = Array.Empty<string>();
        public List<RegDto> registry { get; set; } = new(); public List<SvcDto> services { get; set; } = new();
        public string note { get; set; } = "";
        public string impact { get; set; } = "Small"; public string evidence { get; set; } = ""; public bool laptopUnsafe { get; set; }
        public int minBuild { get; set; }
    }
    private sealed record RegDto(string path, string name, string type, string value);
    private sealed record SvcDto(string name, string startup);

    /// <summary>Tweaks imported from WinUtil (tools/import_winutil.py) + PerfLoop's own evidence-based ones.</summary>
    public static IReadOnlyList<Tweak> Load(int? windowsBuild = null)
    {
        var build = windowsBuild ?? Environment.OSVersion.Version.Build;
        return LoadAll().Where(t => !(t.LaptopUnsafe && SystemFacts.IsLaptop) && build >= t.MinWindowsBuild).ToList();
    }

    /// <summary>Every tweak we know, including ones hidden on this PC. Used to name an old journal entry whose tweak is no longer offered here.</summary>
    public static IReadOnlyList<Tweak> LoadAll()
    {
        var list = new List<Tweak>();
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("winutil.catalog.json")!;
        foreach (var d in JsonSerializer.Deserialize<List<Dto>>(s)!)
            list.Add(new Tweak
            {
                Id = d.id, Source = d.source, Name = Loc.T(d.name), Description = Loc.T(d.description),
                Risk = Enum.Parse<Risk>(d.risk, true), MinProfile = Enum.Parse<Profile>(d.minProfile, true),
                Tags = d.tags, Note = Loc.T(d.note), Impact = Enum.Parse<Impact>(d.impact, true), Evidence = Loc.T(d.evidence), LaptopUnsafe = d.laptopUnsafe, MinWindowsBuild = d.minBuild,
                Registry = d.registry.Select(r => new RegistryOp(r.path, r.name, r.type, r.value)).ToList(),
                Services = d.services.Select(x => new ServiceOp(x.name, x.startup)).ToList(),
            });
        list.AddRange(Own());
        foreach (var t in list) t.How = TweakHow.For(t.Id);
        return list;
    }

    private static IEnumerable<Tweak> Own()
    {
        yield return new Tweak
        {
            Id = "own.gamedvr", Name = Loc.T("إيقاف التسجيل الخفي للألعاب (Xbox)"),
            Description = Loc.T("ويندوز ما يسجّل لعبتك بالخلفية طوال الوقت (ميزة Xbox اللي ما تستخدمها غالباً)."),
            Evidence = Loc.T("مايكروسوفت نفسها تقول إن التسجيل بالخلفية أكثر ما يؤثر على الأداء في هذه الميزة. المقدار يختلف حسب جهازك ولعبتك — قِسه."),
            Risk = Risk.Low, MinProfile = Profile.Gaming, Impact = Impact.Situational, Tags = new[] { "gaming", "gpu" },
            Registry =
            {
                new("HKCU:\\System\\GameConfigStore", "GameDVR_Enabled", "DWord", "0"),
                new("HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\GameDVR", "AppCaptureEnabled", "DWord", "0"),
            },
        };
        yield return new Tweak
        {
            Id = "own.highperf", Name = Loc.T("أقصى أداء للمعالج (خطة الطاقة)"),
            Description = Loc.T("المعالج يبقى جاهزاً بأعلى سرعة دائماً. للكمبيوتر المكتبي فقط، ويزيد الحرارة والكهرباء وقت الراحة."),
            Evidence = Loc.T("AMD توصي معالجات Ryzen 5000 بخطة Balanced الافتراضية، والمراجع المستقلة تتحدث عن فرق ضئيل أو معدوم تحت حمل الألعاب. اختياري — فعّله فقط إن أثبت القياس فرقاً."),
            Risk = Risk.Low, MinProfile = Profile.Extreme, Impact = Impact.Unproven, Tags = new[] { "cpu" }, PowerScheme = HighPerformance, LaptopUnsafe = true,
        };
        yield return new Tweak
        {
            Id = "own.powerthrottle", Name = Loc.T("منع ويندوز من إبطاء البرامج لتوفير الطاقة"),
            Description = Loc.T("ويندوز ما يخفّض سرعة بعض البرامج في الخلفية لتوفير الكهرباء."),
            Evidence = Loc.T("الميزة موجهة أساساً للّابتوب على البطارية؛ على المكتبي المتصل بالكهرباء أثرها غالباً معدوم. خيار للمتقدّمين فقط."),
            Risk = Risk.Low, MinProfile = Profile.Extreme, Impact = Impact.Unproven, Tags = new[] { "cpu" }, LaptopUnsafe = true,
            Registry = { new("HKLM:\\SYSTEM\\CurrentControlSet\\Control\\Power\\PowerThrottling", "PowerThrottlingOff", "DWord", "1") },
        };
        yield return new Tweak
        {
            Id = "own.startupdelay", Source = "win11debloat", Name = Loc.T("تشغيل برامج البداية فوراً بدون تأخير"),
            Description = Loc.T("ويندوز يؤخّر تشغيل برامجك بعد الدخول بعدة ثواني عمداً. هذا يلغي التأخير فتجهز سطح المكتب أسرع."),
            Evidence = Loc.T("إعداد موثّق في ويندوز (Serialize). يسرّع جهوزية سطح المكتب بعد الدخول، وما يأثر على الفريمات."),
            Risk = Risk.Low, MinProfile = Profile.Safe, Impact = Impact.Small, Tags = new[] { "boot" },
            Registry = { new(@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\Serialize", "StartupDelayInMSec", "DWord", "0") },
        };
        yield return new Tweak
        {
            Id = "own.hibernate", Source = "winutil", Name = Loc.T("إيقاف السبات لتحرير مساحة من القرص"),
            Description = Loc.T("ويندوز يحجز ملفاً ضخماً على القرص C (حوالي نصف حجم رامك) لخاصية السبات. إيقافها يحرر هذه المساحة. للكمبيوتر المكتبي."),
            Evidence = Loc.T("يحرر مساحة فعلية ومضمونة. تكلفته: يعطّل «التشغيل السريع» فقد يطول الإقلاع قليلاً."),
            Risk = Risk.Low, MinProfile = Profile.Gaming, Impact = Impact.Small, Tags = new[] { "disk" }, LaptopUnsafe = true,
            Registry = { new(@"HKLM:\SYSTEM\CurrentControlSet\Control\Session Manager\Power", "HibernateEnabled", "DWord", "0") },
            Commands = { new("powercfg.exe", "/hibernate off", "/hibernate on") },
        };
        yield return new Tweak
        {
            Id = "own.visualfx", Name = Loc.T("تقليل الحركات في واجهة ويندوز"),
            Description = Loc.T("يقلل رسوم الإغلاق/الفتح المتحركة في سطح المكتب."),
            Evidence = Loc.T("يخص سرعة استجابة الواجهة وليس FPS الألعاب. مفيد للأجهزة الضعيفة فقط."),
            Risk = Risk.Low, MinProfile = Profile.Extreme, Impact = Impact.Quality, Tags = new[] { "ui" },
            Registry =
            {
                new("HKCU:\\Control Panel\\Desktop\\WindowMetrics", "MinAnimate", "String", "0"),
                new("HKCU:\\Software\\Microsoft\\Windows\\CurrentVersion\\Explorer\\Advanced", "TaskbarAnimations", "DWord", "0"),
            },
        };
    }
}
