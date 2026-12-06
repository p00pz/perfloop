using System.Windows;
using System.Windows.Controls;
using PerfLoop.App.Services;
using System.ServiceProcess;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.App.Pages;

public partial class ToolsPage : UserControl
{
    private readonly TempCleaner _cleaner = new();
    public ToolsPage() { InitializeComponent(); MarkLang(); }

    /// <summary>The active choice is drawn as the filled button.</summary>
    private void MarkLang()
    {
        var pref = Loc.Preference;
        foreach (var b in new[] { LangAuto, LangAr, LangEn })
            b.Style = (Style)FindResource((string)b.Tag == pref ? "PrimaryButton" : "GhostButton");
    }

    private async void Lang_Click(object s, RoutedEventArgs e)
    {
        var pick = (string)((Button)s).Tag;
        if (pick == Loc.Preference) return;
        var target = pick == "auto" ? Loc.FromWindows() : pick;
        // only the restart text needs to be understood by the user, so show it in the language they chose
        var was = Loc.Lang; Loc.Lang = target;
        string title = Loc.T("تغيير اللغة"), body = Loc.T("راح نعيد تشغيل التطبيق لتطبيق اللغة الجديدة. ما يضيع شيء من إعداداتك."), ok = Loc.T("أعد التشغيل");
        Loc.Lang = was;
        if (!await Svc.Ui.Confirm(title, body, Array.Empty<string>(), ok)) return;
        Loc.SavePreference(pick);
        App.Restart();
    }

    private async void OnLoaded(object s, RoutedEventArgs e)
    {
        var scan = await Task.Run(_cleaner.Scan);
        TxtClean.Text = scan.Files == 0 ? Loc.T("نظيف — ما في ملفات مؤقتة قديمة.") : Loc.F("لقينا ‎{0}‎ (‎{1:N0}‎ ملف) من الملفات المؤقتة القديمة.", UiKit.Bytes(scan.Bytes), scan.Files);
        BtnClean.IsEnabled = scan.Files > 0;
        RefreshSensorCard(); LoadStartup();
    }

    private void LoadStartup()
    {
        StartupList.Children.Clear();
        List<Core.Startup.StartupItem> items; try { items = Core.Startup.StartupManager.List(); } catch { items = new(); }
        if (items.Count == 0) { StartupList.Children.Add(new TextBlock { Text = Loc.T("ما في برامج بدء تشغيل ظاهرة هنا."), Style = (Style)FindResource("Body") }); return; }
        foreach (var it in items)
        {
            var critical = Core.Startup.StartupManager.IsCritical(it);
            var g = new Grid { Margin = new Thickness(0, 6, 0, 6) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tx = new StackPanel();
            tx.Children.Add(new TextBlock { Text = it.Name, Style = (Style)FindResource("H3"), HorizontalAlignment = HorizontalAlignment.Left });
            if (critical) tx.Children.Add(new TextBlock { Text = Loc.T("برنامج حماية أو نظام — ننصح تتركه شغّال"), Style = (Style)FindResource("Small") });
            var sw = new System.Windows.Controls.Primitives.ToggleButton { Style = (Style)FindResource("Switch"), IsChecked = it.Enabled, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(20, 0, 0, 0) };
            var item = it; sw.Click += (_, _) =>
            {
                try { Core.Startup.StartupManager.SetEnabled(item, sw.IsChecked == true); Svc.Ui.Toast(sw.IsChecked == true ? Loc.F("{0}: يشتغل مع ويندوز", item.Name) : Loc.F("{0}: لن يشتغل مع ويندوز", item.Name)); }
                catch (Exception ex) { sw.IsChecked = !sw.IsChecked; Svc.Ui.Toast(Loc.T("تعذّر التغيير: ") + ex.Message, false); }
            };
            Grid.SetColumn(sw, 1); g.Children.Add(tx); g.Children.Add(sw); StartupList.Children.Add(g);
        }
    }

    private List<(CheckBox box, Core.Doctor.InstalledApp app)> _appx = new();
    private async void AppxScan_Click(object s, RoutedEventArgs e)
    {
        BtnAppxScan.IsEnabled = false; BtnAppxScan.Content = Loc.T("جارٍ البحث…"); AppxList.Children.Clear(); _appx.Clear();
        List<Core.Doctor.InstalledApp> found; try { found = await Core.Doctor.AppxDebloat.ListInstalledAsync(); } catch { found = new(); }
        BtnAppxScan.IsEnabled = true; BtnAppxScan.Content = Loc.T("ابحث مرة ثانية");
        if (found.Count == 0) { AppxList.Children.Add(new TextBlock { Text = Loc.T("ما لقينا برامج جاهزة غير ضرورية — جهازك نظيف."), Style = (Style)FindResource("Body") }); BtnAppxRemove.Visibility = Visibility.Collapsed; return; }
        foreach (var a in found)
        {
            var cb = new CheckBox { Content = a.Friendly, IsChecked = true, Margin = new Thickness(0, 4, 0, 4), Foreground = UiKit.Res("Fg") };
            _appx.Add((cb, a)); AppxList.Children.Add(cb);
        }
        BtnAppxRemove.Visibility = Visibility.Visible;
    }

    private async void AppxRemove_Click(object s, RoutedEventArgs e)
    {
        var pick = _appx.Where(x => x.box.IsChecked == true).Select(x => x.app).ToList(); if (pick.Count == 0) return;
        if (!await Svc.Ui.Confirm(Loc.T("حذف برامج ويندوز الجاهزة"), Loc.T("راح نحذفها من حسابك. ما تأثر على ويندوز، وتقدر تنزّلها من متجر مايكروسوفت متى ما تبي."), pick.Select(a => a.Friendly), Loc.T("احذف"))) return;
        BtnAppxRemove.IsEnabled = false; int n;
        using (Svc.Ui.Busy(Loc.F("نحذف {0} برنامج…", pick.Count))) n = await Core.Doctor.AppxDebloat.RemoveAsync(pick);
        BtnAppxRemove.IsEnabled = true; Svc.Ui.Toast(Loc.F("حذفنا {0} من {1} برنامج", n, pick.Count), n == pick.Count);
        AppxScan_Click(s, e);
    }

    private static bool PawnIoInstalled() => System.ServiceProcess.ServiceController.GetServices().Any(s => s.ServiceName.Equals("PawnIO", StringComparison.OrdinalIgnoreCase));

    private void RefreshSensorCard()
    {
        var ok = Svc.Monitor.Latest?.Snap.CpuTempC is not null;
        TxtSensor.Text = ok ? Loc.T("شغّالة ✓ — نقرأ حرارة المعالج ونحذّرك لو سخّن.") : PawnIoInstalled() ? Loc.T("البرنامج مثبّت لكن الحرارة ما زالت غير مقروءة. جرّب «إعادة الفحص»، وإن استمر فغالباً المعالج ما يدعمها.") : Loc.T("حرارة المعالج غير ظاهرة الحين. ثبّت برنامجاً صغيراً وتظهر (معالجات Ryzen وبعض Intel).");
        BtnSensor.Content = PawnIoInstalled() ? Loc.T("إعادة الفحص") : Loc.T("فعّل القراءة"); BtnSensor.Visibility = TxtSensorHelp.Visibility = ok ? Visibility.Collapsed : Visibility.Visible;
    }

    private async void Sensor_Click(object s, RoutedEventArgs e)
    {
        if (!PawnIoInstalled())
        {
            if (!await Svc.Ui.Confirm(Loc.T("قراءة حرارة المعالج"), Loc.T("برنامج صغير موقّع (اسمه PawnIO) يخلّي ويندوز يسمح لنا نقرأ حرارة المعالج. ننزّله من مصدر ويندوز الرسمي، وحجمه 3 ميجا تقريباً."), new[] { Loc.T("حجمه 3 ميجا تقريباً"), Loc.T("تقدر تحذفه لاحقاً من «التطبيقات المثبتة» في ويندوز"), Loc.T("ما يغيّر أي إعداد في جهازك") }, Loc.T("ثبّت"))) return;
            BtnSensor.IsEnabled = false; TxtSensor.Text = Loc.T("جارٍ التنزيل والتثبيت…");
            var code = await Task.Run(() =>
            {
                var psi = new System.Diagnostics.ProcessStartInfo("winget", "install --id namazso.PawnIO -e --silent --accept-package-agreements --accept-source-agreements") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                try { using var p = System.Diagnostics.Process.Start(psi)!; p.StandardOutput.ReadToEnd(); p.WaitForExit(); return p.ExitCode; } catch { return -1; }
            });
            if (code != 0 && !PawnIoInstalled()) { Svc.Ui.Toast(Loc.T("فشل التثبيت — تأكد من اتصال الإنترنت وتوفر winget"), false); RefreshSensorCard(); return; }
        }
        await Task.Run(() => Svc.Sensors.Reopen()); await Task.Delay(1800);
        RefreshSensorCard(); Svc.Ui.Toast(Svc.Monitor.Latest?.Snap.CpuTempC is not null ? Loc.T("تم — صرنا نقرأ حرارة المعالج") : Loc.T("ثُبّت التعريف؛ جرّب إعادة تشغيل التطبيق"), Svc.Monitor.Latest?.Snap.CpuTempC is not null);
    }

    private async void Clean_Click(object s, RoutedEventArgs e)
    {
        if (!await Svc.Ui.Confirm(Loc.T("تنظيف الملفات المؤقتة"), Loc.T("راح نحذف نهائياً ملفات temp الأقدم من يوم. ما يمكن التراجع عن هذا الحذف، لكنها ملفات مؤقتة بطبيعتها."), new[] { Loc.T("مجلد temp للمستخدم"), Loc.T("مجلد Windows\\Temp") }, Loc.T("احذف"))) return;
        BtnClean.IsEnabled = false; Core.Tweaks.CleanScan r; using (Svc.Ui.Busy(Loc.T("ننظّف الملفات المؤقتة…"))) r = await Task.Run(_cleaner.Clean);
        TxtClean.Text = Loc.F("تم تحرير ‎{0}‎.", UiKit.Bytes(r.Bytes)); Svc.Ui.Toast(Loc.F("تم تحرير ‎{0}‎", UiKit.Bytes(r.Bytes)));
    }

    private async void Rp_Click(object s, RoutedEventArgs e)
    {
        BtnRp.IsEnabled = false; var ok = await Task.Run(() => TweakEngine.EnsureRestorePoint());
        BtnRp.IsEnabled = true; Svc.Ui.Toast(ok switch { TweakEngine.RestoreResult.Created => Loc.T("أُنشئت نقطة الاستعادة"), TweakEngine.RestoreResult.RecentExists => Loc.T("عندك نقطة استعادة خلال آخر 24 ساعة — يكفي"), _ => Loc.T("تعذّر الإنشاء — غالباً «حماية النظام» مطفأة في ويندوز") }, ok != TweakEngine.RestoreResult.Failed);
    }
}
