using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using PerfLoop.App.Controls;
using PerfLoop.App.Services;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Doctor;
using PerfLoop.Core.Tweaks;
using PerfLoop.Core;

namespace PerfLoop.App.Pages;

public partial class HomePage : UserControl
{
    private readonly StatTile _cpu = new(Loc.T("المعالج"), "IcCpu"), _gpu = new(Loc.T("كرت الشاشة"), "IcGpu"), _ram = new(Loc.T("الذاكرة (RAM)"), "IcRam"), _disk = new(Loc.T("القرص"), "IcDisk");

    public HomePage()
    {
        InitializeComponent();
        foreach (var t in new[] { _cpu, _gpu, _ram, _disk }) Tiles.Children.Add(t);
        _cpu.Margin = new Thickness(0, 0, 7, 0); _gpu.Margin = new Thickness(7, 0, 7, 0); _ram.Margin = new Thickness(7, 0, 7, 0); _disk.Margin = new Thickness(7, 0, 0, 0);
        if (!Svc.Monitor.Scan.Done && Svc.Monitor.Latest is null) foreach (var t in new[] { _cpu, _gpu, _ram, _disk }) t.StartLoading();
    }

    private static readonly string[] StepNames = { Loc.T("حرارة المعالج وكرت الشاشة"), Loc.T("البرامج المفتوحة وما تاخذه من الذاكرة"), Loc.T("القرص والذاكرة وإعدادات الشاشة"), Loc.T("تجهيز التقرير") };

    private void OnLoaded(object s, RoutedEventArgs e)
    {
        Svc.Monitor.Updated += Render; Svc.Monitor.ScanChanged += ApplyScan;
        ApplyScan(Svc.Monitor.Scan); if (Svc.Monitor.Latest is { } l) Render(l); RefreshUndo();
    }
    private void OnUnloaded(object s, RoutedEventArgs e) { Svc.Monitor.Updated -= Render; Svc.Monitor.ScanChanged -= ApplyScan; }
    private void RefreshUndo() => BtnUndo.Visibility = Svc.Engine.Journal().Count > 0 && Svc.Monitor.Scan.Done ? Visibility.Visible : Visibility.Collapsed;

    private static string L(string v) => "‎" + v + "‎";
    private static Color C(Brush b) => ((SolidColorBrush)b).Color;
    private static Brush Tint(Brush b, byte a) { var c = C(b); return new SolidColorBrush(Color.FromArgb(a, c.R, c.G, c.B)); }

    // ---------------------------------------------------------------- scan progress
    private void ApplyScan(ScanStage st)
    {
        bool scanning = !st.Done;
        var vis = scanning ? Visibility.Visible : Visibility.Collapsed; var inv = scanning ? Visibility.Collapsed : Visibility.Visible;
        ScanSpin.Visibility = ScanIcon.Visibility = ScanPanel.Visibility = vis;
        OrbIconBox.Visibility = OrbDisc.Visibility = ActionRow.Visibility = TxtPromise.Visibility = inv;
        if (scanning)
        {
            ProblemsSection.Visibility = NotesSection.Visibility = ChecksSection.Visibility = LastSection.Visibility = Visibility.Collapsed; GameBadge.Visibility = Visibility.Collapsed; MachineRow.Visibility = Visibility.Collapsed;
            SetHero(UiKit.Res("Accent"));
            OrbRing.Stroke = Tint(UiKit.Res("Accent"), 50); OrbRing.Fill = Tint(UiKit.Res("Accent"), 14);
            TxtHead.Text = Loc.T("جارٍ فحص جهازك…"); TxtSub.Text = st.Text;
            var beat = new System.Windows.Media.Animation.DoubleAnimation(1, 1.16, TimeSpan.FromMilliseconds(520)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = new System.Windows.Media.Animation.SineEase() };
            ScanScale.BeginAnimation(ScaleTransform.ScaleXProperty, beat); ScanScale.BeginAnimation(ScaleTransform.ScaleYProperty, beat);
            ScanBarT.BeginAnimation(TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(-130, 340, TimeSpan.FromMilliseconds(1250)) { RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever, EasingFunction = new System.Windows.Media.Animation.SineEase { EasingMode = System.Windows.Media.Animation.EasingMode.EaseInOut } });
            BuildSteps(st.Step);
        }
        else
        {
            ScanScale.BeginAnimation(ScaleTransform.ScaleXProperty, null); ScanScale.BeginAnimation(ScaleTransform.ScaleYProperty, null); ScanBarT.BeginAnimation(TranslateTransform.XProperty, null);
            MachineRow.Visibility = Visibility.Visible; _last = ""; _lastNotes = ""; RefreshUndo();
            if (Svc.Monitor.Latest is { } l) Render(l);
        }
    }

    private void BuildSteps(int current)
    {
        ScanSteps.Children.Clear();
        for (int i = 0; i < StepNames.Length; i++)
        {
            int n = i + 1; bool done = n < current, now = n == current;
            var dot = new Ellipse { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Fill = done ? UiKit.Res("Good") : now ? UiKit.Res("Accent") : new SolidColorBrush(Color.FromRgb(0x2C, 0x33, 0x47)) };
            if (now) dot.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.25, 1, TimeSpan.FromMilliseconds(600)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 3, 0, 3) };
            row.Children.Add(dot);
            row.Children.Add(new TextBlock { Text = StepNames[i] + (done ? "  ✓" : ""), Margin = new Thickness(12, 0, 0, 0), FontSize = 13.5, Foreground = done ? UiKit.Res("Muted") : now ? UiKit.Res("Fg") : UiKit.Res("Faint") });
            ScanSteps.Children.Add(row);
        }
    }

    /// <summary>The hero card takes the colour of the current state (green / amber / red / blue) so the status reads before any word.</summary>
    private void SetHero(Brush b)
    {
        var c = C(b);
        Hero.BorderBrush = Tint(b, 110);
        Hero.Background = new LinearGradientBrush(Color.FromArgb(34, c.R, c.G, c.B), Color.FromRgb(0x15, 0x19, 0x22), 20);
    }

    // ---------------------------------------------------------------- live render
    public void Render(LiveState s)
    {
        var sn = s.Snap; var m = Svc.Monitor;
        _cpu.Set(L($"{sn.CpuTotalLoadPct:F0}%"), sn.CpuTempC is { } ct ? Loc.F("الحرارة {0:F0}°م{1}", ct, UiKit.TempWord(ct, 75, 85)) : Loc.T("الحرارة غير متاحة"), UiKit.Cpu(sn.CpuTotalLoadPct, sn.CpuTempC), m.Cpu, UiKit.TempBrush(sn.CpuTempC, 75, 85));
        _gpu.Set(L($"{sn.GpuLoadPct:F0}%"), sn.GpuTempC is { } gt ? Loc.F("الحرارة {0:F0}°م{1}", gt, UiKit.TempWord(gt, 75, 83)) : "—", UiKit.Gpu(sn.GpuLoadPct, sn.GpuTempC), m.Gpu, UiKit.TempBrush(sn.GpuTempC, 75, 83));
        _ram.Set(L($"{sn.RamUsedPct:F0}%"), Svc.Monitor.Doctor is { } dd ? Loc.F("من {0:F0} جيجا", dd.TotalRamGb) : Loc.T("من الذاكرة مستخدمة"), UiKit.Ram(sn.RamUsedPct), m.Ram, UiKit.LoadBrush(sn.RamUsedPct, 75, 85));
        _disk.Set(L($"{sn.DiskBusyPct:F0}%"), Loc.T("نشاط القرص"), UiKit.Disk(sn.DiskBusyPct), m.Disk);

        if (!m.Scan.Done) return;   // the status appears only when the whole scan is finished
        GameBadge.Visibility = sn.ActiveGame is null ? Visibility.Collapsed : Visibility.Visible;
        TxtGame.Text = sn.ActiveGame is null ? "" : Loc.F("تلعب الآن: {0}", sn.ActiveGame);
        var parts = new List<(string icon, string text, bool latin)>();
        if (!string.IsNullOrWhiteSpace(sn.CpuName)) parts.Add(("IcCpu", sn.CpuName!, true));
        if (!string.IsNullOrWhiteSpace(sn.GpuName)) parts.Add(("IcGpu", sn.GpuName!, true));
        if (m.Doctor is { } d) parts.Add(("IcRam", Loc.F("{0:F0} جيجا رام", d.TotalRamGb), false));
        var mkey = string.Join("|", parts.Select(p => p.text));
        if (mkey != _machineKey)
        {
            _machineKey = mkey; MachineRow.Children.Clear();
            foreach (var (icon, text, latin) in parts)
            {
                var chip = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 4, 12, 5), Margin = new Thickness(0, 0, 8, 6), Background = new SolidColorBrush(Color.FromArgb(22, 255, 255, 255)) };
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                row.Children.Add(UiKit.Icon(icon, UiKit.Res("Faint"), 14));
                row.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource("Small"), FontSize = 12.5, Margin = new Thickness(8, 0, 0, 0), Foreground = UiKit.Res("Muted"), FlowDirection = latin || !Loc.IsArabic ? FlowDirection.LeftToRight : FlowDirection.RightToLeft, TextWrapping = TextWrapping.NoWrap });
                chip.Child = row; MachineRow.Children.Add(chip);
            }
        }
        ApplyStatus(s);
    }

    private void ApplyStatus(LiveState s)
    {
        var fs = s.Findings.Where(f => f.Code != "ok").ToList();
        var problems = fs.Where(f => f.Severity >= Severity.Warning || f.FixId != null).ToList();
        var notes = fs.Except(problems).ToList();
        var checks = BuildChecks(s);
        int pending = Svc.Monitor.Pending; bool canFix = pending > 0 || Actions.ClosableHogs().Count > 0;
        bool crit = problems.Any(f => f.Severity == Severity.Critical);
        Brush col; string icon, head, sub;
        if (problems.Count > 0)
        {
            col = UiKit.Res(crit ? "Bad" : "Warn"); icon = "IcBang";
            int n = problems.Count;
            head = crit ? Loc.T("جهازك فيه مشاكل تبطّئ الألعاب") : n == 1 ? Loc.T("لقينا شيء واحد يبطّئ جهازك") : n == 2 ? Loc.T("لقينا شيئين يبطّئون جهازك") : Loc.F("لقينا {0} أشياء تبطّئ جهازك", n);
            sub = canFix ? Loc.T("اضغط «أصلح جهازي» ونسوي الإصلاحات الآمنة، وبعدها نوريك الأرقام اللي تغيّرت فعلاً.") : Loc.T("هذي أشياء ما نقدر نصلحها ببرنامج. تحت شرح كل واحدة ووش تسوي.");
        }
        else if (pending > 0)
        {
            col = UiKit.Res("Accent"); icon = "IcBolt";
            head = Loc.T("جهازك سليم، وفيه تحسينات جاهزة");
            sub = Loc.F("جاهز للتطبيق: {0} آمنة للألعاب. نوريك قبلها وش بتتغيّر.", UiKit.Plural(pending, Loc.T("تحسين واحد"), Loc.T("تحسينان"), Loc.T("تحسينات"), Loc.T("تحسيناً")));
        }
        else
        {
            col = UiKit.Res("Good"); icon = "IcTick";
            head = Loc.T("جهازك سليم، وما لقينا شيء يبطّئه");
            sub = Loc.F("{0} فحوصات حقيقية على جهازك وكلها سليمة. هذا ما يعني فريمات أعلى بالضرورة، فلو تبي تعرف أداء لعبتك بالأرقام قِسها بنفسك.", checks);
        }
        TxtHead.Text = head; TxtSub.Text = sub; SetHero(col);
        var cc = C(col); var dark = Color.FromRgb((byte)(cc.R * 0.55), (byte)(cc.G * 0.55), (byte)(cc.B * 0.55));
        OrbRing.Stroke = Tint(col, 80); OrbRing.Fill = Tint(col, 18);
        OrbDisc.Fill = new LinearGradientBrush(cc, dark, 60); OrbGlow.Color = cc;
        OrbIcon.Data = UiKit.Geo(icon);
        // one clear next step in every state: fix what can be fixed, otherwise go measure a real game
        BtnOpt.Tag = canFix ? "fix" : "proof"; BtnOpt.Content = canFix ? Loc.T("أصلح جهازي") : Loc.T("قِس أداء لعبتك");
        BtnOpt.Style = (Style)FindResource("PrimaryButton");
        BtnRescan.Visibility = canFix ? Visibility.Collapsed : Visibility.Visible;
        RefreshUndo();

        ProblemsSection.Visibility = problems.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        TxtProblemsCount.Text = problems.Count.ToString(); TxtProblemsCount.Foreground = col; ProblemsChip.Background = Tint(col, 34);
        RenderCards(Problems, problems, ref _last);
        NotesSection.Visibility = notes.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        RenderCards(Notes, notes, ref _lastNotes, small: true);
        BuildLast();
    }

    private enum Lv { Good, Info, Warn, Bad }
    private Brush LvBrush(Lv l) => UiKit.Res(l switch { Lv.Good => "Good", Lv.Info => "Accent", Lv.Warn => "Warn", _ => "Bad" });

    /// <summary>The "what we checked" list: each row is a real measurement of this PC with its own verdict. Returns how many rows are fully healthy.</summary>
    private int BuildChecks(LiveState s)
    {
        var sn = s.Snap; var d = Svc.Monitor.Doctor; var f = Svc.Monitor.Facts;
        Lv Of(params string[] codes) { var hit = s.Findings.Where(x => codes.Contains(x.Code)).Select(x => x.Severity).DefaultIfEmpty((Severity)(-1)).Max(); return hit == Severity.Critical ? Lv.Bad : hit == Severity.Warning ? Lv.Warn : hit == Severity.Info ? Lv.Info : Lv.Good; }
        var rows = new List<(Lv lv, string title, string value)>();
        if (d is not null && sn.RamUsedPct is { } rp) rows.Add((Of("ram.small", "ram.low", "ram.pressure", "ram.high"), Loc.T("الذاكرة (RAM)"), Loc.F("{0:F1} من {1:F0} جيجا مستخدمة", rp / 100 * d.TotalRamGb, d.TotalRamGb)));
        if (f is { Ram.Count: > 0 } && f.Ram.Max(r => r.RatedMHz) > 0) { int rated = f.Ram.Max(r => r.RatedMHz), cfg = f.Ram.Max(r => r.ConfiguredMHz); rows.Add((Of("ram.xmp", "ram.single"), Loc.T("سرعة الذاكرة"), cfg >= rated ? Loc.F("{0} MHz — تشتغل بسرعتها الكاملة", cfg) : Loc.F("{0} MHz من أصل {1} MHz", cfg, rated))); }
        if (d is not null)
        {
            var hogs = Actions.ClosableHogs(); double hogGb = hogs.Sum(h => h.RamMb) / 1024;
            rows.Add((Of("hogs"), Loc.T("البرامج الثقيلة المفتوحة"), hogs.Count == 0 ? Loc.T("ما في برامج ثقيلة") : Loc.F("{0} برامج تاخذ {1:F1} جيجا", hogs.Count, hogGb)));
            rows.Add((Of("disk.hdd", "disk.health"), Loc.T("قرص ويندوز"), (d.SystemDrive == DriveKind.Ssd ? Loc.T("SSD سريع") : d.SystemDrive == DriveKind.Hdd ? Loc.T("HDD بطيء") : Loc.T("النوع غير معروف")) + (d.DiskHealth == 0 ? Loc.T(" · صحته سليمة") : "")));
            rows.Add((Of("startup.many"), Loc.T("برامج تشتغل مع ويندوز"), Loc.F("{0} برامج", d.StartupEnabled)));
        }
        if (sn.CpuTempC is not null || sn.GpuTempC is not null)
        {
            var t = new List<string>(); if (sn.CpuTempC is { } ct) t.Add(Loc.F("المعالج {0:F0}°م", ct)); if (sn.GpuTempC is { } gt) t.Add(Loc.F("الكرت {0:F0}°م", gt));
            bool hot = sn.CpuTempC >= 85 || sn.GpuTempC >= 83, warm = sn.CpuTempC >= 75 || sn.GpuTempC >= 75;
            rows.Add((hot ? Lv.Bad : warm ? Lv.Warn : Lv.Good, Loc.T("الحرارة"), string.Join(" · ", t)));
        }
        if (f?.Display is { } dp) rows.Add((Of("display.hz"), Loc.T("تردد الشاشة"), dp.CurrentHz >= dp.MaxHz ? Loc.F("{0}Hz — أعلى تردد متاح", dp.CurrentHz) : Loc.F("{0}Hz من أصل {1}Hz", dp.CurrentHz, dp.MaxHz)));
        if (f is not null) rows.Add((Of("disk.space"), Loc.T("المساحة الفاضية"), Loc.F("{0:F0} جيجا فاضية على قرص ويندوز", f.SystemDriveFreeGb)));

        Checks.Children.Clear();
        foreach (var (lv, title, value) in rows)
        {
            var b = LvBrush(lv);
            var card = new Border { Style = (Style)FindResource("CardBox"), Padding = new Thickness(16, 13, 16, 13), CornerRadius = new CornerRadius(14), Margin = new Thickness(0, 0, 0, 10) };
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var badge = new Border { Width = 34, Height = 34, CornerRadius = new CornerRadius(17), Background = Tint(b, 32), VerticalAlignment = VerticalAlignment.Center,
                Child = new Viewbox { Width = 16, Height = 16, FlowDirection = FlowDirection.LeftToRight, Child = new Canvas { Width = 24, Height = 24, Children = { new Path { Data = UiKit.Geo(lv == Lv.Good ? "IcTick" : lv == Lv.Info ? "IcInfo" : "IcWarn"), Stroke = b, StrokeThickness = 2.2, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round } } } } };
            var tx = new StackPanel { Margin = new Thickness(14, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(tx, 1);
            tx.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("Small"), FontSize = 12.5 });
            tx.Children.Add(new TextBlock { Text = value, Style = (Style)FindResource("H3"), FontSize = 14, LineHeight = 22, Margin = new Thickness(0, 1, 0, 0) });
            g.Children.Add(badge); g.Children.Add(tx); card.Child = g; Checks.Children.Add(card);
        }
        ChecksSection.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        return rows.Count(r => r.lv == Lv.Good) == rows.Count ? rows.Count : 0;
    }

    /// <summary>Shows the last real before/after the doctor measured, so the app proves itself instead of just promising.</summary>
    private void BuildLast()
    {
        var r = Core.Doctor.ResultStore.Load();
        if (r is null) { LastSection.Visibility = Visibility.Collapsed; return; }
        LastSection.Visibility = Visibility.Visible;
        TxtLastWhen.Text = r.At.ToString("yyyy-MM-dd  HH:mm");
        LastNumbers.Children.Clear();
        void Num(string label, string from, string to, bool better)
        {
            var box = new StackPanel { Margin = new Thickness(0, 0, 36, 0) };
            box.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("Small") });
            var row = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left };
            row.Children.Add(new TextBlock { Text = from, Style = (Style)FindResource("Big"), FontSize = 22, LineHeight = 30, Foreground = UiKit.Res("Faint") });
            row.Children.Add(new TextBlock { Text = "  →  ", Style = (Style)FindResource("Big"), FontSize = 18, LineHeight = 30, Foreground = UiKit.Res("Faint") });
            row.Children.Add(new TextBlock { Text = to, Style = (Style)FindResource("Big"), FontSize = 22, LineHeight = 30, Foreground = UiKit.Res(better ? "Good" : "Fg") });
            box.Children.Add(row); LastNumbers.Children.Add(box);
        }
        Num(Loc.T("الذاكرة المستخدمة (جيجا)"), (r.RamBeforeMb / 1024).ToString("F1"), (r.RamAfterMb / 1024).ToString("F1"), r.RamAfterMb < r.RamBeforeMb - 50);
        Num(Loc.T("العمليات الشغّالة"), r.ProcsBefore.ToString(), r.ProcsAfter.ToString(), r.ProcsAfter < r.ProcsBefore);
        LastLines.Children.Clear();
        foreach (var line in r.Lines) LastLines.Children.Add(new TextBlock { Text = "• " + line, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 2, 0, 0) });
    }

    private string _last = "", _lastNotes = "", _machineKey = "";
    private void RenderCards(StackPanel host, IReadOnlyList<Finding> fs, ref string lastKey, bool small = false)
    {
        var key = string.Join("|", fs.Select(f => f.Code + f.Title + f.Detail + f.FixId)); if (key == lastKey) return; lastKey = key;
        host.Children.Clear();
        foreach (var f in fs)
        {
            var brush = f.Severity switch { Severity.Critical => UiKit.Res("Bad"), Severity.Warning => UiKit.Res("Warn"), _ => UiKit.Res("Accent") };
            var row = new Border { Style = (Style)FindResource("CardBox"), Padding = new Thickness(20, small ? 14 : 18, 20, small ? 14 : 18), CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 10), BorderBrush = small ? UiKit.Res("Line") : Tint(brush, 90) };
            var g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); g.ColumnDefinitions.Add(new ColumnDefinition());
            var badge = new Border { Width = small ? 36 : 44, Height = small ? 36 : 44, CornerRadius = new CornerRadius(small ? 11 : 14), Background = Tint(brush, 30), VerticalAlignment = VerticalAlignment.Top, Child = UiKit.Icon(f.Severity >= Severity.Warning ? "IcWarn" : "IcShield", brush, small ? 18 : 22) };
            g.Children.Add(badge);
            var tx = new StackPanel { Margin = new Thickness(16, 0, 0, 0) }; Grid.SetColumn(tx, 1);
            tx.Children.Add(new TextBlock { Text = f.Title, Style = (Style)FindResource("H3") });
            tx.Children.Add(new TextBlock { Text = f.Detail, Style = (Style)FindResource("Body"), Margin = new Thickness(0, 3, 0, 0) });
            if (f.FixId is not null)
            {
                var fix = new Button { Content = f.FixLabel, Style = (Style)FindResource("GhostButton"), HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 14, 0, 0) };
                var captured = f; fix.Click += async (_, _) => { fix.IsEnabled = false; await Actions.RunFix(captured); RefreshUndo(); fix.IsEnabled = true; };
                tx.Children.Add(fix);
            }
            g.Children.Add(tx); row.Child = g; host.Children.Add(row);
        }
    }

    private async void Optimize_Click(object s, RoutedEventArgs e)
    {
        if ((BtnOpt.Tag as string) == "proof") { Svc.Ui.Navigate("proof"); return; }
        BtnOpt.IsEnabled = false;
        try { await Actions.RunDoctor(); } finally { BtnOpt.IsEnabled = true; RefreshUndo(); }
    }

    private void Copy_Click(object s, RoutedEventArgs e)
    {
        try { Clipboard.SetText(Actions.BuildReport()); Svc.Ui.Toast(Loc.T("نسخنا التقرير — الصقه في أي منتدى أو محادثة تطلب فيها مساعدة")); }
        catch { Svc.Ui.Toast(Loc.T("تعذّر النسخ"), false); }
    }

    private void Rescan_Click(object s, RoutedEventArgs e) => Svc.Monitor.Rescan();

    private async void Undo_Click(object s, RoutedEventArgs e)
    {
        if (!await Svc.Ui.Confirm(Loc.T("تراجع عن كل التغييرات؟"), Loc.T("راح نرجّع كل إعداد غيّرناه لقيمته الأصلية بالضبط."), Svc.Engine.Journal().Select(j => Actions.NameOf(j.TweakId)), Loc.T("تراجع"))) return;
        var err = await Actions.RevertAll(); RefreshUndo();
        Svc.Ui.Toast(err is null ? Loc.T("رجعنا كل شيء كما كان") : Loc.T("تعذّر التراجع: ") + err, err is null);
    }
}
