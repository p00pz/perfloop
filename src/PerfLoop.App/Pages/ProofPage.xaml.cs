using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PerfLoop.App.Services;
using PerfLoop.Core.Bench;
using PerfLoop.Core.Sensors;
using PerfLoop.Core;

namespace PerfLoop.App.Pages;

public partial class ProofPage : UserControl
{
    public sealed record GameRow(string Title, string ExeName, string Tag, int Pid);
    private readonly List<RunStats> _before = new(), _after = new();
    private bool _busy;
    private const int Delay = 10;

    public ProofPage() { InitializeComponent(); }

    private void OnLoaded(object s, RoutedEventArgs e) { if (Games.Items.Count == 0) RefreshGames(); }
    private void Refresh_Click(object s, RoutedEventArgs e) => RefreshGames();
    private void GoOpt_Click(object s, RoutedEventArgs e) => Svc.Ui.Navigate("opt");

    private async void RefreshGames()
    {
        var list = await Task.Run(GameDetector.Find);
        Games.ItemsSource = list.Select(g => new GameRow(string.IsNullOrWhiteSpace(g.Title) ? g.ProcessName : g.Title, g.ExeName, g.LikelyGame ? Loc.T("لعبة محتملة") : "", g.Pid)).ToList();
        TxtNoGame.Visibility = list.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        if (list.Count > 0) Games.SelectedIndex = 0;
    }

    private int Seconds => D30.IsChecked == true ? 30 : D120.IsChecked == true ? 120 : 60;
    private void CapBefore_Click(object s, RoutedEventArgs e) => _ = Capture(_before, Loc.T("قبل"));
    private void CapAfter_Click(object s, RoutedEventArgs e) => _ = Capture(_after, Loc.T("بعد"));

    private async Task Capture(List<RunStats> into, string label)
    {
        if (_busy) return;
        var manual = TxtManual.Text.Trim();
        GameRow? game = manual.Length > 0 ? new GameRow(manual, manual.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? manual : manual + ".exe", "", 0) : Games.SelectedItem as GameRow;
        if (game is null) { Svc.Ui.Toast(Loc.T("اختر لعبتك أولاً (الخطوة 1)"), false); return; }
        _busy = true; ProgBox.Visibility = Visibility.Visible; int total = Delay + Seconds, elapsed = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        timer.Tick += (_, _) =>
        {
            elapsed++; Prog.Value = 100.0 * elapsed / total;
            TxtProg.Text = elapsed <= Delay ? Loc.F("ارجع للعبة الآن (Alt+Tab) — يبدأ القياس بعد {0} ثانية…", Delay - elapsed + 1) : Loc.F("جارٍ القياس «{0}» — العب عادي. باقي {1} ثانية", label, Math.Max(0, total - elapsed));
        };
        TxtProg.Text = Loc.F("ارجع للعبة الآن (Alt+Tab) — يبدأ القياس بعد {0} ثواني…", Delay); Prog.Value = 0; timer.Start();
        try
        {
            var r = await new PresentMonRunner().CaptureAsync(game.ExeName, Seconds, Delay);
            into.Add(r); Svc.Ui.Toast(Loc.F("تم القياس «{0}»: {1:F0} فريم/ثانية", label, r.AvgFps));
        }
        catch (Exception ex)
        {
            Svc.Ui.Toast(Loc.T("ما قدرنا نقيس اللعبة — تأكد إنها تعمل وكانت ظاهرة أثناء القياس"), false);
            System.Diagnostics.Debug.WriteLine(ex);
        }
        finally { timer.Stop(); _busy = false; ProgBox.Visibility = Visibility.Collapsed; UpdateCounts(); }
        if (_before.Count > 0 && _after.Count > 0) ShowResult();
    }

    private void UpdateCounts()
    {
        TxtBeforeN.Text = _before.Count > 0 ? Loc.F("تم {0} قياس", _before.Count) + (_before.Count < 3 ? Loc.T(" — يُفضّل 3 لدقة أعلى") : " ✓") : "";
        TxtAfterN.Text = _after.Count > 0 ? Loc.F("تم {0} قياس", _after.Count) + (_after.Count < 3 ? Loc.T(" — يُفضّل 3 لدقة أعلى") : " ✓") : "";
    }

    private static readonly (string key, string label, string hint)[] Labels =
    {
        ("Avg FPS", Loc.T("متوسط الفريمات (FPS)"), Loc.T("كم فريم في الثانية تحصل غالباً")),
        ("1% low avg", Loc.T("ثبات اللعبة (أسوأ 1% من الوقت)"), Loc.T("كلما ارتفع الرقم قلّ التقطيع")),
        ("P0.1 FPS", Loc.T("أسوأ لحظات اللعبة"), Loc.T("الوقفات القصيرة المزعجة")),
        ("Stutter %", Loc.T("نسبة التقطيع"), Loc.T("كلما قلّ الرقم كان أفضل")),
        ("Display latency ms", Loc.T("سرعة ظهور الصورة على الشاشة (ms)"), Loc.T("كلما قلّ الرقم كانت الاستجابة أسرع — ليس تأخّر الماوس بالضبط")),
    };

    private void ShowResult()
    {
        var c = BenchComparer.Compare(_before, _after);
        ResBox.Visibility = Visibility.Visible; Rows.Children.Clear();
        var (txt, brush) = c.Verdict switch
        {
            Verdict.Improved => (Loc.T("تحسّنت فعلاً"), UiKit.Res("Good")), Verdict.Regressed => (Loc.T("الأداء تراجع"), UiKit.Res("Bad")), _ => (Loc.T("ما في فرق ملحوظ"), UiKit.Res("Warn")),
        };
        TxtVerdict.Text = txt; TxtVerdict.Foreground = brush; TxtVerdictSub.Text = (c.Preliminary ? Loc.T("نتيجة مبدئية — ") : "") + c.Summary + (c.Preliminary ? Loc.T("  كرّر القياس 3 مرات لكل جانب لنتيجة موثوقة.") : "");
        foreach (var (key, label, hint) in Labels)
        {
            var d = c.Deltas.FirstOrDefault(x => x.Name == key); if (d is null) continue; double gain = d.HigherIsBetter ? d.Pct : -d.Pct;
            var col = gain >= c.NoiseThresholdPct ? UiKit.Res("Good") : gain <= -c.NoiseThresholdPct ? UiKit.Res("Bad") : UiKit.Res("Muted");
            var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var l = new StackPanel(); l.Children.Add(new TextBlock { Text = label, Style = (Style)FindResource("H3") }); l.Children.Add(new TextBlock { Text = hint, Style = (Style)FindResource("Small") });
            var r = new StackPanel { Orientation = Orientation.Horizontal, FlowDirection = FlowDirection.LeftToRight, VerticalAlignment = VerticalAlignment.Center };
            r.Children.Add(new TextBlock { Text = $"{d.Before:F1}  →  {d.After:F1}", Style = (Style)FindResource("H3"), TextWrapping = TextWrapping.NoWrap, Foreground = UiKit.Res("Muted") });
            r.Children.Add(new TextBlock { Text = $"{d.Pct:+0.0;-0.0;0.0}%", Style = (Style)FindResource("H2"), Foreground = col, Margin = new Thickness(18, 0, 0, 0), TextWrapping = TextWrapping.NoWrap, Width = 90 });
            Grid.SetColumn(r, 1); g.Children.Add(l); g.Children.Add(r); Rows.Children.Add(g);
        }
    }

    /// <summary>Snapshot-mode only: synthetic runs so the result card can be reviewed visually.</summary>
    public void ShowDemo()
    {
        RunStats R(double a, double p1, double st) => new(5000, 60, a, p1, p1 * .85, p1 * .9, p1 * .75, st, 2);
        _before.Clear(); _after.Clear();
        _before.AddRange(new[] { R(141, 88, 2.1), R(139, 86, 2.3), R(143, 87, 2.0) });
        _after.AddRange(new[] { R(144, 97, 1.2), R(146, 99, 1.1), R(145, 98, 1.3) });
        UpdateCounts(); ShowResult();
    }

    private void Clear_Click(object s, RoutedEventArgs e) { _before.Clear(); _after.Clear(); ResBox.Visibility = Visibility.Collapsed; UpdateCounts(); }
}
