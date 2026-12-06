using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PerfLoop.App.Pages;
using PerfLoop.App.Services;
using PerfLoop.Core;

namespace PerfLoop.App;

public partial class MainWindow : Window, IUiHost
{
    private readonly Dictionary<string, UserControl> _pages = new();
    private TaskCompletionSource<bool>? _dlg;
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4.5) };

    public MainWindow()
    {
        // the layout direction follows the device (like native Windows apps), while the text language is a separate choice
        FlowDirection = Loc.LayoutRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        InitializeComponent();
        Svc.Ui = this;
        _pages["home"] = new HomePage(); _pages["opt"] = new OptimizePage(); _pages["mon"] = new MonitorPage();
        _pages["proof"] = new ProofPage(); _pages["tools"] = new ToolsPage();
        Navigate("home");
        _toastTimer.Tick += (_, _) => { _toastTimer.Stop(); ToastBox.BeginAnimation(OpacityProperty, new DoubleAnimation(0, TimeSpan.FromMilliseconds(250))); };
        StateChanged += (_, _) => Root.Margin = WindowState == WindowState.Maximized ? new Thickness(7) : new Thickness(0);
        Loaded += (_, _) => { Svc.Monitor.Start(); var a = Environment.GetCommandLineArgs(); var i = Array.IndexOf(a, "--snap"); if (i >= 0 && i + 1 < a.Length) _ = SnapSafe(a[i + 1]); };
        Closed += (_, _) => { Svc.Monitor.Stop(); Svc.Sensors.Dispose(); };
        Svc.Monitor.Updated += s => TxtUndo.Text = Svc.Engine.Journal().Count is var n and > 0 ? Loc.F("{0} مطبّقة. كلها تتراجع بضغطة.", Pages.UiKit.Plural(n, Loc.T("تحسين واحد"), Loc.T("تحسينان"), Loc.T("تحسينات"), Loc.T("تحسيناً"))) : Loc.T("ما طبّقنا شيء بعد. أي تغيير يتراجع بضغطة.");
    }

    /// <summary>Developer aid: renders every page to PNG (used to review the UI without a human at the screen).</summary>
    private async Task SnapSafe(string dir)
    {
        try { await SnapAsync(dir); }
        catch (Exception ex) { Directory.CreateDirectory(dir); File.WriteAllText(Path.Combine(dir, "error.txt"), ex.ToString()); Application.Current.Shutdown(1); }
    }

    private async Task SnapAsync(string dir)
    {
        Directory.CreateDirectory(dir);
        var sb = new System.Text.StringBuilder();
        foreach (var ff in System.Windows.Media.Fonts.GetFontFamilies(new Uri("pack://application:,,,/PerfLoop;component/Fonts/")))
        {
            sb.AppendLine("FAMILY: " + ff.Source + " | " + string.Join(",", ff.FamilyNames.Values));
            foreach (var tf in ff.GetTypefaces()) { tf.TryGetGlyphTypeface(out var gt); sb.AppendLine($"   weight={tf.Weight} style={tf.Style} face={(gt == null ? "?" : string.Join(",", gt.FaceNames.Values))} file={gt?.FontUri.Segments.Last()}"); }
        }
        File.WriteAllText(Path.Combine(dir, "fonts.txt"), sb.ToString());
        Height = 1180;
        // screenshots must never touch the real history: sample result goes to a temp file
        PerfLoop.Core.Doctor.ResultStore.PathOverride = Path.Combine(dir, "last-sample.json");
        PerfLoop.Core.Doctor.ResultStore.Save(new PerfLoop.Core.Doctor.SavedResult(DateTime.Now.AddMinutes(-12), new List<string> { Loc.T("أغلقنا 3 برنامج وحرّرنا 1.8 جيجا من الذاكرة"), Loc.T("عدد العمليات الشغّالة: كان 214 وصار 191") }, 9400, 7600, 214, 191));
        void Shot(string name) { UpdateLayout(); var b = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); b.Render(this); var en = new System.Windows.Media.Imaging.PngBitmapEncoder(); en.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(b)); using var fs = File.Create(Path.Combine(dir, name + ".png")); en.Save(fs); }
        await Task.Delay(300); Shot("scan0"); await Task.Delay(1200); Shot("scan1");
        using (var bz = Busy(Loc.T("نقفل البرامج الثقيلة…"))) { await Task.Delay(500); Shot("busy"); }
        await Task.Delay(6000);
        foreach (var p in new[] { "home", "opt", "mon", "proof", "tools" })
        {
            Navigate(p); await Task.Delay(1200); UpdateLayout();
            var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
            rtb.Render(this);
            var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb));
            using var f = File.Create(Path.Combine(dir, p + ".png")); enc.Save(f);
        }
        // expanded tweak cards (the "how it works" text) for review
        Navigate("opt"); await Task.Delay(600);
        static IEnumerable<T> Find<T>(DependencyObject d) where T : DependencyObject { for (int k = 0; k < System.Windows.Media.VisualTreeHelper.GetChildrenCount(d); k++) { var c = System.Windows.Media.VisualTreeHelper.GetChild(d, k); if (c is T x) yield return x; foreach (var y in Find<T>(c)) yield return y; } }
        foreach (var tb in Find<TextBlock>(this).Where(x => x.Text == Loc.T("كيف يشتغل وكم يفيد؟")).Take(3).ToList())
            tb.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
        await Task.Delay(500); UpdateLayout();
        { var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); rtb.Render(this);
          var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(rtb)); using var f2 = File.Create(Path.Combine(dir, "opt-open.png")); enc.Save(f2); }
        // synthetic "problems" state so the review can see the red/amber layout
        Svc.Monitor.Stop(); Navigate("home"); await Task.Delay(400);
        if (Svc.Monitor.Latest is { } lat)
        {
            var fake = new[] {
                new PerfLoop.Core.Diagnostics.Finding("hogs", PerfLoop.Core.Diagnostics.Severity.Warning, Loc.T("برامج ثقيلة مفتوحة تاخذ ذاكرة جهازك"), Loc.T("Chrome: 2.4 جيجا. Discord: 0.9 جيجا. لو قفلتها تتحرر ذاكرة فعلية للعبتك."), Array.Empty<string>(), "close.hogs", Loc.T("أغلق البرامج الثقيلة")),
                new PerfLoop.Core.Diagnostics.Finding("disk.hdd", PerfLoop.Core.Diagnostics.Severity.Critical, Loc.T("ويندوز مثبّت على قرص بطيء (HDD)"), Loc.T("هذا أكبر سبب للتقطيع وبطء التحميل. الحل الوحيد قرص SSD، وما في برنامج يصلحه."), Array.Empty<string>(), null, null),
                new PerfLoop.Core.Diagnostics.Finding("startup.many", PerfLoop.Core.Diagnostics.Severity.Info, Loc.T("9 برامج تشتغل مع ويندوز"), Loc.T("كل برنامج ياخذ ذاكرة من أول ما تفتح الجهاز."), Array.Empty<string>(), "nav.tools", Loc.T("اختر اللي توقفه")),
                new PerfLoop.Core.Diagnostics.Finding("security.vbs", PerfLoop.Core.Diagnostics.Severity.Info, Loc.T("ميزة أمان تكلّف أحياناً بعض الفريمات"), Loc.T("ميزة «سلامة الذاكرة» تحميك لكن قد تنقص 0–10% من الفريمات حسب اللعبة."), Array.Empty<string>(), null, null) };
            ((HomePage)_pages["home"]).Render(lat with { Findings = fake });
            await Task.Delay(500); Shot("problems");
        }
        Navigate("proof"); ((ProofPage)_pages["proof"]).ShowDemo(); await Task.Delay(900); UpdateLayout();
        var r3 = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); r3.Render(this);
        var e3 = new System.Windows.Media.Imaging.PngBitmapEncoder(); e3.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r3));
        using (var f3 = File.Create(Path.Combine(dir, "result.png"))) e3.Save(f3);
        Navigate("home"); Toast(Loc.T("تم تطبيق 4 تحسينات")); _ = Confirm(Loc.T("هذا اللي راح نسويه لجهازك"), Loc.T("احفظ شغلك أولاً. كل إعداد نغيّره نسجّله ونرجّعه بضغطة."), new[] { Loc.T("إغلاق Chrome: يحرر 2.1 جيجا"), Loc.T("وضع الألعاب في ويندوز"), Loc.T("إيقاف التسجيل الخفي للألعاب (Xbox)") }, Loc.T("نعم، حسّن"));
        await Task.Delay(900); UpdateLayout();
        var r2 = new System.Windows.Media.Imaging.RenderTargetBitmap((int)ActualWidth, (int)ActualHeight, 96, 96, System.Windows.Media.PixelFormats.Pbgra32); r2.Render(this);
        var e2 = new System.Windows.Media.Imaging.PngBitmapEncoder(); e2.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(r2));
        using (var f2 = File.Create(Path.Combine(dir, "dialog.png"))) e2.Save(f2);
        Application.Current.Shutdown();
    }

    public void Navigate(string page)
    {
        Host.Content = _pages[page];
        (page switch { "home" => NavHome, "opt" => NavOpt, "mon" => NavMon, "proof" => NavProof, _ => NavTools }).IsChecked = true;
        _pages[page].Opacity = 0; _pages[page].BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(220)));
    }

    private void Nav_Click(object sender, RoutedEventArgs e) =>
        Navigate(sender == NavHome ? "home" : sender == NavOpt ? "opt" : sender == NavMon ? "mon" : sender == NavProof ? "proof" : "tools");

    public void Toast(string message, bool good = true)
    {
        ToastText.Text = message; ToastDot.Fill = (System.Windows.Media.Brush)FindResource(good ? "Good" : "Warn");
        ToastBox.BeginAnimation(OpacityProperty, new DoubleAnimation(1, TimeSpan.FromMilliseconds(200)));
        _toastTimer.Stop(); _toastTimer.Start();
    }

    private int _busyCount;
    private sealed class BusyHandle : IBusy
    {
        private readonly MainWindow _w; private bool _done;
        public BusyHandle(MainWindow w) => _w = w;
        public void Update(string text) => _w.BusyText.Text = text;
        public void Dispose() { if (_done) return; _done = true; if (--_w._busyCount <= 0) { _w._busyCount = 0; _w.BusyLayer.Visibility = Visibility.Collapsed; } }
    }
    public IBusy Busy(string text) { _busyCount++; BusyText.Text = text; BusyLayer.Visibility = Visibility.Visible; return new BusyHandle(this); }

    private DispatcherTimer? _dlgTimer;
    public Task<bool> Confirm(string title, string body, IEnumerable<string> bullets, string okText, int timeoutSec = 0, bool showCancel = true)
    {
        DlgCancelBtn.Visibility = showCancel ? Visibility.Visible : Visibility.Collapsed;
        _dlgTimer?.Stop();
        DlgTitle.Text = title; DlgBody.Text = body; DlgList.ItemsSource = bullets.ToList(); DlgOk.Content = okText;
        DlgLayer.Visibility = Visibility.Visible;
        _dlg = new TaskCompletionSource<bool>();
        if (timeoutSec > 0)
        {
            int left = timeoutSec; DlgOk.Content = $"{okText} ({left})";
            _dlgTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _dlgTimer.Tick += (_, _) => { left--; if (left <= 0) CloseDlg(false); else DlgOk.Content = $"{okText} ({left})"; };
            _dlgTimer.Start();
        }
        return _dlg.Task;
    }
    private void CloseDlg(bool r) { _dlgTimer?.Stop(); DlgLayer.Visibility = Visibility.Collapsed; _dlg?.TrySetResult(r); }
    private void DlgOk_Click(object s, RoutedEventArgs e) => CloseDlg(true);
    private void DlgCancel_Click(object s, RoutedEventArgs e) => CloseDlg(false);

    private void Min_Click(object s, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Max_Click(object s, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Close_Click(object s, RoutedEventArgs e) => Close();
}
