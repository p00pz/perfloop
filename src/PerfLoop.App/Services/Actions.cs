using PerfLoop.Core.Audit;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Doctor;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.App.Services;

public sealed record ApplyResult(int Applied, int Total, TweakEngine.RestoreResult RestorePoint, IReadOnlyList<string> Errors);

public static class Actions
{
    private static TweakEngine.RestoreResult? _restore;

    public static IReadOnlyList<PlannedTweak> PlanFor(Profile p)
    {
        var findings = Svc.Monitor.Latest?.Findings ?? Array.Empty<Finding>();
        return Planner.Plan(Svc.Catalog, findings, p, t => { try { return Svc.Engine.IsApplied(t); } catch { return false; } });
    }

    /// <summary>Creates a restore point once per session, then applies every tweak, journaling each one.</summary>
    public static Task<ApplyResult> Apply(IReadOnlyList<Tweak> tweaks) => Task.Run(() =>
    {
        _restore ??= TweakEngine.EnsureRestorePoint("PerfLoop - before optimization");
        var rp = _restore.Value;
        int ok = 0; var errs = new List<string>();
        foreach (var t in tweaks)
            try
            {
                if (!Svc.Engine.IsJournaled(t.Id)) Svc.Engine.Apply(t);
                else if (!Svc.Engine.IsApplied(t) && !Svc.Engine.Reassert(t)) throw new InvalidOperationException(Loc.T("ويندوز ما قبل التغيير فرجّعنا كل شيء كما كان"));
                ok++;
            }
            catch (Exception ex) { errs.Add($"{t.Name}: {ex.Message}"); }
        Svc.Monitor.Invalidate();
        return new ApplyResult(ok, tweaks.Count, rp, errs);
    });

    public static string Describe(ApplyResult r) => (r.Errors.Count == 0 ? Loc.F("تم تطبيق {0} تحسينات", r.Applied) : Loc.F("طُبّق {0} من {1} — بعضها فشل", r.Applied, r.Total))
        + r.RestorePoint switch
        {
            TweakEngine.RestoreResult.Created => Loc.T(" · أُنشئت نقطة استعادة"),
            TweakEngine.RestoreResult.RecentExists => Loc.T(" · عندك نقطة استعادة حديثة"),
            _ => Loc.T(" · بدون نقطة استعادة (حماية النظام مطفأة)، لكن كل تغيير يتراجع من هنا"),
        };

    /// <summary>Friendly name for a journal id (catalog tweaks, or the per-game GPU preference we create on the fly).</summary>
    public static string NameOf(string id) =>
        (Svc.Catalog.FirstOrDefault(t => t.Id == id) ?? TweakCatalog.LoadAll().FirstOrDefault(t => t.Id == id))?.Name
        ?? (id.StartsWith("gpupref:") ? Loc.T("كرت الشاشة القوي للعبة: ") + System.IO.Path.GetFileName(id[8..]) : id);

    /// <summary>Heavy programs we are allowed to ask to close (never Windows, drivers, security or the running game).</summary>
    public static List<AppHog> ClosableHogs() => Svc.Monitor.Doctor?.Hogs.Where(h => h.Closable && (h.RamMb >= 300 || h.CpuPct >= 5)).Take(8).ToList() ?? new();

    /// <summary>Closes heavy programs and returns what really changed (measured, not estimated).</summary>
    public static async Task<(CloseResultSummary summary, Metrics before, Metrics after)> CloseHogs(IReadOnlyList<AppHog> hogs)
    {
        var before = await Task.Run(SystemMetrics.Capture);
        var r = await PcDoctor.CloseAsync(hogs);
        await Task.Delay(1200);
        var after = await Task.Run(SystemMetrics.Capture);
        return (new CloseResultSummary(r.Closed, r.StillOpen), before, after);
    }
    public sealed record CloseResultSummary(int Closed, IReadOnlyList<string> StillOpen);

    private static string Gb(double mb) => PcDoctor.Gb(mb);

    /// <summary>The real before/after numbers, in plain words. Only things we actually measured.</summary>
    public static List<string> Receipt(Metrics b, Metrics a, int tweaksApplied, CloseResultSummary? closed)
    {
        var o = new List<string>();
        var freed = b.RamUsedMb - a.RamUsedMb;
        if (closed is { Closed: > 0 }) o.Add(Loc.F("أغلقنا {0} برنامج", closed.Closed) + (freed >= 100 ? Loc.F(" وحرّرنا {0} جيجا من الذاكرة (كانت {1} وصارت {2})", Gb(freed), Gb(b.RamUsedMb), Gb(a.RamUsedMb)) : ""));
        if (b.Processes - a.Processes >= 3) o.Add(Loc.F("عدد العمليات الشغّالة: كان {0} وصار {1}", b.Processes, a.Processes));
        if (tweaksApplied > 0) o.Add(Loc.F("طبّقنا {0} إعداد تخفيف — كلها تتراجع بضغطة", tweaksApplied));
        if (closed is { StillOpen.Count: > 0 }) o.Add(Loc.T("ما قدرنا نقفل (ربما عندها شغل غير محفوظ): ") + string.Join(Loc.T("، "), closed.StillOpen));
        if (o.Count == 0) o.Add(Loc.T("جهازك كان نظيف — ما احتاج شيء"));
        return o;
    }

    /// <summary>Plain-text summary of this PC and what we found, ready to paste into a forum/chat when asking for help.</summary>
    public static string BuildReport()
    {
        var sb = new System.Text.StringBuilder(); var l = Svc.Monitor.Latest; var d = Svc.Monitor.Doctor;
        sb.AppendLine(Loc.T("تقرير جهاز — PerfLoop")); sb.AppendLine(Loc.F("التاريخ: {0:yyyy-MM-dd HH:mm}", DateTime.Now));
        sb.AppendLine(Loc.F("النظام: {0}", Environment.OSVersion.VersionString));
        if (l is not null)
        {
            var sn = l.Snap;
            sb.AppendLine(Loc.F("المعالج: {0}", sn.CpuName ?? "—") + (sn.CpuTempC is { } ct ? $" ({ct:F0}°C)" : ""));
            sb.AppendLine(Loc.F("كرت الشاشة: {0}", sn.GpuName ?? "—") + (sn.GpuTempC is { } gt ? $" ({gt:F0}°C)" : ""));
            sb.AppendLine(Loc.F("الذاكرة: {0:F0} GB — مستخدم {1:F0}%", d?.TotalRamGb, sn.RamUsedPct));
        }
        if (d is not null) sb.AppendLine(Loc.F("قرص النظام: {0}", (d.SystemDrive == DriveKind.Ssd ? "SSD" : d.SystemDrive == DriveKind.Hdd ? "HDD" : Loc.T("غير معروف"))));
        sb.AppendLine(); sb.AppendLine(Loc.T("اللي لقيناه:"));
        var fs = l?.Findings.Where(f => f.Code != "ok").ToList() ?? new();
        if (fs.Count == 0) sb.AppendLine(Loc.T("- ما لقينا شيء يبطّئ الجهاز"));
        foreach (var f in fs) sb.AppendLine($"- {f.Title}: {f.Detail}");
        var j = Svc.Engine.Journal(); if (j.Count > 0) { sb.AppendLine(); sb.AppendLine(Loc.T("تحسينات مطبّقة:")); foreach (var x in j) sb.AppendLine("- " + NameOf(x.TweakId)); }
        return sb.ToString();
    }

    /// <summary>The home-page button: closes heavy programs + applies safe tweaks, then shows what actually changed.</summary>
    public static async Task RunDoctor()
    {
        var plan = PlanFor(Profile.Gaming); var hogs = ClosableHogs();
        if (plan.Count == 0 && hogs.Count == 0) { Svc.Ui.Toast(Loc.T("جهازك نظيف — ما لقينا شيء نصلحه الحين")); return; }
        var bullets = hogs.Select(h => Loc.F("إغلاق {0}: يحرر {1} جيجا", h.Friendly, Gb(h.RamMb))).Concat(plan.Select(p => p.Tweak.Name)).ToList();
        var body = (hogs.Count > 0 ? Loc.T("احفظ شغلك أولاً: البرامج المفتوحة راح نطلب منها تقفل. ") : "") + Loc.T("كل إعداد نغيّره نسجّله ونرجّعه بضغطة.");
        if (!await Svc.Ui.Confirm(Loc.T("هذا اللي راح نسويه لجهازك"), body, bullets, Loc.T("ابدأ"))) return;
        Metrics before, after; CloseResultSummary? cs = null; int applied = 0; var errors = new List<string>();
        using (var busy = Svc.Ui.Busy(Loc.T("نسجّل حالة جهازك قبل التغيير…")))
        {
            before = await Task.Run(SystemMetrics.Capture);
            if (hogs.Count > 0) { busy.Update(Loc.T("نطلب من البرامج الثقيلة تقفل…")); cs = (await CloseHogs(hogs)).summary; }
            if (plan.Count > 0) { busy.Update(Loc.T("نطبّق إعدادات التخفيف…")); var r = await Apply(plan.Select(p => p.Tweak).ToList()); applied = r.Applied; errors.AddRange(r.Errors); }
            busy.Update(Loc.T("نقيس النتيجة الفعلية…"));
            after = await Task.Run(SystemMetrics.Capture);
        }
        var lines = Receipt(before, after, applied, cs);
        if (errors.Count > 0) lines.Add(Loc.T("تعذّر: ") + errors[0]);
        ResultStore.Save(new SavedResult(DateTime.Now, lines, before.RamUsedMb, after.RamUsedMb, before.Processes, after.Processes));
        Svc.Monitor.Invalidate(); Svc.Monitor.RefreshAudit();
        await Svc.Ui.Confirm(Loc.T("النتيجة الفعلية"), Loc.T("هذي الأرقام اللي قسناها فعلاً قبل وبعد:"), lines, Loc.T("تمام"), 0, false);
    }

    /// <summary>Runs the one-click fix attached to a finding.</summary>
    public static async Task RunFix(Finding f)
    {
        switch (f.FixId)
        {
            case "close.hogs":
            {
                var hogs = ClosableHogs(); if (hogs.Count == 0) { Svc.Ui.Toast(Loc.T("ما في برامج نقفلها الحين")); return; }
                if (!await Svc.Ui.Confirm(Loc.T("إغلاق البرامج الثقيلة"), Loc.T("احفظ شغلك أولاً. نطلب من كل برنامج يقفل نفسه، وإن كان عنده شغل غير محفوظ يسألك."), hogs.Select(h => Loc.F("{0}: {1} جيجا", h.Friendly, Gb(h.RamMb))), Loc.T("أغلقها"))) return;
                CloseResultSummary cs; Metrics b, a;
                using (Svc.Ui.Busy(Loc.T("نطلب من البرامج تقفل…"))) { (cs, b, a) = await CloseHogs(hogs); }
                Svc.Monitor.RefreshAudit();
                var rl = Receipt(b, a, 0, cs); ResultStore.Save(new SavedResult(DateTime.Now, rl, b.RamUsedMb, a.RamUsedMb, b.Processes, a.Processes));
                await Svc.Ui.Confirm(Loc.T("النتيجة الفعلية"), Loc.T("هذي الأرقام اللي قسناها فعلاً:"), rl, Loc.T("تمام"), 0, false); break;
            }
            case "nav.tools": Svc.Ui.Navigate("tools"); break;
            case "refresh.max":
            {
                var d = DisplayControl.Read(); if (d is null) return;
                int prev = d.CurrentHz;
                if (!await Task.Run(() => DisplayControl.TrySetRefresh(d.MaxHz))) { Svc.Ui.Toast(Loc.T("ويندوز رفض هذا التردد — غيّره من إعدادات العرض المتقدمة"), false); return; }
                bool keep = await Svc.Ui.Confirm(Loc.T("هل الصورة ظاهرة وواضحة؟"), Loc.F("غيّرنا تردد الشاشة من {0}Hz إلى {1}Hz. إن ما ضغطت «أبقِه» خلال 15 ثانية نرجّع القديم تلقائياً.", prev, d.MaxHz), Array.Empty<string>(), Loc.T("نعم، أبقِه"), 15);
                if (!keep) { await Task.Run(() => DisplayControl.TrySetRefresh(prev)); Svc.Ui.Toast(Loc.T("رجّعنا التردد السابق")); }
                else Svc.Ui.Toast(Loc.F("الشاشة تعمل الآن على {0}Hz", d.MaxHz));
                Svc.Monitor.RefreshAudit(); break;
            }
            case "gpu.pref":
            {
                var path = Svc.Monitor.Latest?.Snap.ActiveGamePath; if (path is null) { Svc.Ui.Toast(Loc.T("شغّل اللعبة أولاً ثم جرّب"), false); return; }
                var t = SystemAudit.GpuPreferenceTweak(path);
                if (!await Svc.Ui.Confirm(Loc.T("تشغيل اللعبة على الكرت القوي"), Loc.T("نضيف إعداد «أداء عالٍ» لهذه اللعبة في ويندوز (نفس صفحة Graphics settings). يتراجع من زر التراجع."), new[] { System.IO.Path.GetFileName(path) }, Loc.T("طبّق"))) return;
                var r = await Apply(new[] { t });
                Svc.Ui.Toast(r.Errors.Count == 0 ? Loc.T("تم — أعد تشغيل اللعبة ليتفعّل") : Loc.T("تعذّر التطبيق: ") + r.Errors[0], r.Errors.Count == 0);
                Svc.Monitor.RefreshAudit(); break;
            }
        }
    }

    public static Task<string?> Revert(string id) => Task.Run(() =>
    { try { Svc.Engine.Revert(id); Svc.Monitor.Invalidate(); return (string?)null; } catch (Exception ex) { return ex.Message; } });

    public static Task<string?> RevertAll() => Task.Run(() =>
    { try { Svc.Engine.RevertAll(); Svc.Monitor.Invalidate(); return (string?)null; } catch (Exception ex) { return ex.Message; } });
}
