using PerfLoop.Core.Sensors;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.Core.Diagnostics;

public enum Severity { Info, Warning, Critical }

public sealed record Finding(string Code, Severity Severity, string Title, string Detail, string[] RecommendedTweaks, string? FixId = null, string? FixLabel = null);

/// <summary>
/// Rule-based bottleneck diagnosis from a sensor snapshot. Pure function => unit-testable.
/// Thresholds are conservative published limits: Ryzen 5000 throttles near 90-95°C; NVIDIA Turing ~83°C boost drop;
/// Windows memory-pressure/paging becomes noticeable above ~85% committed physical RAM; disk time &gt;90% = queue saturation.
/// </summary>
public static class DiagnosticEngine
{
    public static IReadOnlyList<Finding> Diagnose(SystemSnapshot s)
    {
        var f = new List<Finding>();

        if (s.CpuTempC is { } ct && ct >= 90)
            f.Add(new("cpu.thermal", Severity.Critical, Loc.F("المعالج حرارته {0:F0}°م — خطر!", ct),
                Loc.T("عند هذه الحرارة المعالج يبطّئ نفسه عشان ما يحترق، فتنزل الفريمات. الحل مو برمجي: نظّف الغبار من المراوح، غيّر المعجون الحراري، وحسّن تهوية الجهاز."), Array.Empty<string>()));
        else if (s.CpuTempC is { } cw && cw >= 82 && (s.CpuTotalLoadPct ?? 0) >= 50)
            f.Add(new("cpu.hot", Severity.Warning, Loc.F("المعالج ساخن ({0:F0}°م) وهو تحت الحمل", cw), Loc.T("قريب من الحد اللي يبدأ عنده يبطّئ نفسه. راقبه وقت اللعب ونظّف الغبار."), Array.Empty<string>()));

        if (s.GpuTempC is { } gt && gt >= 83)
            f.Add(new("gpu.hot", Severity.Warning, Loc.F("كرت الشاشة ساخن ({0:F0}°م)", gt), Loc.T("عند هذه الحرارة الكرت يخفض سرعته تلقائياً. نظّف الغبار وحسّن تهوية الجهاز، أو زد سرعة المراوح."), Array.Empty<string>()));

        if (s.RamUsedPct is { } r && r >= 85)
            f.Add(new("ram.pressure", Severity.Critical, Loc.F("ذاكرتك ممتلئة ({0:F0}%)", r),
                Loc.T("لما تمتلئ الذاكرة، ويندوز يستخدم القرص بدلها وهذا يسبب تقطيعاً شديداً. أغلق البرامج غير لعبتك."),
                new[] { "win.bgapps", "win.services" }));
        else if (s.RamUsedPct is { } rw && rw >= 75)
            f.Add(new("ram.high", Severity.Warning, Loc.F("ذاكرتك شبه ممتلئة ({0:F0}%)", rw), Loc.T("المساحة المتبقية قليلة للألعاب الحديثة."), new[] { "win.bgapps" }));

        if (s.DiskBusyPct is { } d && d >= 90)
            f.Add(new("disk.busy", Severity.Warning, Loc.F("القرص مشغول جداً ({0:F0}%)", d), Loc.T("غالباً تحديثات أو برنامج بالخلفية يقرأ ويكتب بدون توقف. هذا يسبب تجمّد وبطء في التحميل."), new[] { "win.deliveryopt", "win.activity" }));

        if (s.PowerScheme is not null && s.PowerScheme.Equals(TweakCatalog.Balanced, StringComparison.OrdinalIgnoreCase))
            f.Add(new("power.balanced", Severity.Info, Loc.T("خطة الطاقة «متوازنة»"), Loc.T("على الكمبيوتر المكتبي، خطة «أداء عالٍ» تخلي المعالج يستجيب أسرع. الفرق صغير غالباً — جرّب وقِس."), new[] { "own.highperf" }));

        // bottleneck classification: only meaningful while a game is actually running under load (an idle desktop is never "limited")
        if (s.ActiveGame is not null && (s.GpuLoadPct ?? 0) >= 95)
            f.Add(new("bound.gpu", Severity.Info, Loc.T("كرت الشاشة هو اللي يحدّ فريماتك"), Loc.T("كرتك شغال بأقصى طاقته، فتحسينات ويندوز ما راح ترفع الفريمات كثير. الحل: خفّض الإعدادات أو الدقة، أو فعّل DLSS/FSR إن توفّر."), Array.Empty<string>()));
        else if (s.ActiveGame is not null && (s.CpuMaxCoreLoadPct ?? 0) >= 90 && (s.GpuLoadPct ?? 100) < 85)
            f.Add(new("bound.cpu", Severity.Info, Loc.T("المعالج هو اللي يحدّ فريماتك"), Loc.T("المعالج مضغوط والكرت فاضي. إغلاق البرامج الثانية يفيدك فعلاً هنا."), new[] { "win.bgapps", "own.powerthrottle" }));

        var hog = s.TopProcesses.FirstOrDefault(p => p.CpuPct >= 10 && !string.Equals(p.Name, s.ActiveGame, StringComparison.OrdinalIgnoreCase));
        if (hog is not null)
            f.Add(new("bg.hog", Severity.Warning, Loc.F("برنامج بالخلفية يستهلك المعالج: {0} ({1:F0}%)", hog.Name, hog.CpuPct), Loc.T("إن لم يكن لعبتك، فهو يأخذ من أداء لعبتك."), Array.Empty<string>()));

        if (f.Count == 0) f.Add(new("ok", Severity.Info, Loc.T("ما في اختناق واضح الآن"), Loc.T("شغّل لعبتك وارجع، لأن بعض المشاكل تظهر فقط وقت اللعب."), Array.Empty<string>()));
        if (s.CpuTempC is null)
            f.Add(new("sensor.cpu_temp", Severity.Info, Loc.T("ما نقدر نقرأ حرارة المعالج"), Loc.T("بدونها ما نكشف أكثر سبب لهبوط الأداء: السخونة. فعّل القراءة من «أدوات»."), Array.Empty<string>()));
        return f;
    }
}
