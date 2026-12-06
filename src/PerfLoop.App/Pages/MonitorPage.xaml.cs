using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PerfLoop.App.Controls;
using PerfLoop.App.Services;
using PerfLoop.Core;

namespace PerfLoop.App.Pages;

public partial class MonitorPage : UserControl
{
    private sealed class ChartCard
    {
        public Border Box = null!; public TextBlock Value = null!; public Sparkline Line = null!;
    }
    private readonly ChartCard _cpu, _gpu, _ram, _temp, _ctemp, _vram;

    public MonitorPage()
    {
        InitializeComponent();
        _cpu = Add(Loc.T("ضغط المعالج"), "IcCpu", "#7C9DFF", 100, new Thickness(0, 0, 8, 0));
        _gpu = Add(Loc.T("ضغط كرت الشاشة"), "IcGpu", "#35D0E0", 100, new Thickness(8, 0, 0, 0));
        _ram = Add(Loc.T("الذاكرة المستخدمة"), "IcRam", "#B58CFF", 100, new Thickness(0, 16, 8, 0));
        _ctemp = Add(Loc.T("حرارة المعالج"), "IcTemp", "#FFB84D", 100, new Thickness(8, 16, 0, 0));
        _temp = Add(Loc.T("حرارة كرت الشاشة"), "IcTemp", "#FF7A8A", 100, new Thickness(0, 16, 8, 0));
        _vram = Add(Loc.T("ذاكرة كرت الشاشة"), "IcGpu", "#FF8FD0", 100, new Thickness(8, 16, 0, 0));
    }

    private ChartCard Add(string title, string icon, string color, double max, Thickness margin)
    {
        var cc = new ChartCard();
        var box = new Border { Style = (Style)FindResource("CardBox"), Margin = margin, Padding = new Thickness(22, 18, 22, 18) };
        var s = new StackPanel(); var head = new Grid();
        var left = new StackPanel { Orientation = Orientation.Horizontal };
        left.Children.Add(UiKit.Icon(icon, UiKit.Res("Muted"), 18));
        left.Children.Add(new TextBlock { Text = title, Style = (Style)FindResource("H3"), Margin = new Thickness(10, 0, 0, 0), Foreground = UiKit.Res("Muted") });
        cc.Value = new TextBlock { Style = (Style)FindResource("Big"), FontSize = 26, LineHeight = 32, HorizontalAlignment = HorizontalAlignment.Left, FlowDirection = FlowDirection.LeftToRight };
        head.Children.Add(left); s.Children.Add(head);
        cc.Value.Margin = new Thickness(0, 6, 0, 8); s.Children.Add(cc.Value);
        cc.Line = new Sparkline { Height = 110, Max = max, Stroke = (Color)ColorConverter.ConvertFromString(color), FlowDirection = FlowDirection.LeftToRight };
        s.Children.Add(cc.Line); box.Child = s; cc.Box = box; Charts.Children.Add(box); return cc;
    }

    private async void Net_Click(object s, RoutedEventArgs e)
    {
        BtnNet.IsEnabled = false; BtnNet.Content = Loc.T("جارٍ الفحص…"); NetOut.Children.Clear();
        try
        {
            var r = await Core.Audit.NetworkProbe.RunAsync();
            void Row(string text, Brush b, bool bold = false) => NetOut.Children.Add(new TextBlock { Text = text, Style = (Style)FindResource(bold ? "H3" : "Body"), Foreground = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 6) });
            string P(Core.Audit.PingStats? p, string name) => p is null ? $"{name}: —" : p.Sent == p.Lost ? Loc.F("{0}: لا رد", name) : Loc.F("{0}: ‎{1:F0}‎ms · تذبذب ‎{2:F0}‎ms · ضياع ‎{3:F0}%‎", name, p.AvgMs, p.JitterMs, p.LossPct);
            Row(Loc.F("نوع الاتصال: {0}", (r.IsWifi ? "Wi-Fi" : Loc.T("سلكي / غير معروف"))), UiKit.Res("Muted"));
            Row(P(r.Gateway, Loc.T("الراوتر")), UiKit.Res("Muted")); Row(P(r.Internet, Loc.T("الإنترنت (1.1.1.1)")), UiKit.Res("Muted"));
            foreach (var f in Core.Audit.NetworkProbe.Evaluate(r))
            {
                var b = f.Severity switch { Core.Diagnostics.Severity.Critical => UiKit.Res("Bad"), Core.Diagnostics.Severity.Warning => UiKit.Res("Warn"), _ => UiKit.Res("Good") };
                NetOut.Children.Add(new TextBlock { Text = f.Title, Style = (Style)FindResource("H3"), Foreground = b, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 2) });
                NetOut.Children.Add(new TextBlock { Text = f.Detail, Style = (Style)FindResource("Body"), TextWrapping = TextWrapping.Wrap });
            }
        }
        catch (Exception ex) { App.Log("net probe", ex); Svc.Ui.Toast(Loc.T("تعذّر فحص الشبكة"), false); }
        finally { BtnNet.IsEnabled = true; BtnNet.Content = Loc.T("أعد الفحص"); }
    }

    private readonly Dictionary<ChartCard, Color> _base = new();
    private void Tint(ChartCard c, Brush valueBrush, bool alwaysLevel)
    {
        if (!_base.ContainsKey(c)) _base[c] = c.Line.Stroke;
        bool alert = valueBrush == UiKit.Res("Warn") || valueBrush == UiKit.Res("Bad");
        c.Line.Stroke = alert || alwaysLevel ? ((SolidColorBrush)valueBrush).Color : _base[c];
    }

    private void OnLoaded(object s, RoutedEventArgs e) { Svc.Monitor.Updated += Render; if (Svc.Monitor.Latest is { } l) Render(l); }
    private void OnUnloaded(object s, RoutedEventArgs e) => Svc.Monitor.Updated -= Render;

    private void Render(LiveState st)
    {
        var m = Svc.Monitor; var sn = st.Snap;
        _cpu.Value.Text = $"{sn.CpuTotalLoadPct:F0}%"; _cpu.Line.Values = m.Cpu.ToArray(); _cpu.Value.Foreground = UiKit.LoadBrush(sn.CpuTotalLoadPct);
        _gpu.Value.Text = $"{sn.GpuLoadPct:F0}%"; _gpu.Line.Values = m.Gpu.ToArray(); _gpu.Value.Foreground = UiKit.LoadBrush(sn.GpuLoadPct, 85, 98);
        _ram.Value.Text = $"{sn.RamUsedPct:F0}%"; _ram.Line.Values = m.Ram.ToArray(); _ram.Value.Foreground = UiKit.LoadBrush(sn.RamUsedPct, 75, 85);
        _temp.Value.Text = sn.GpuTempC is { } t ? $"{t:F0}°C{UiKit.TempWord(t, 75, 83)}" : "—"; _temp.Line.Values = m.GpuTemp.ToArray(); _temp.Value.Foreground = UiKit.TempBrush(sn.GpuTempC, 75, 83);
        _vram.Value.Text = sn.GpuMemUsedPct is { } vm ? $"{vm:F0}%" : "—"; _vram.Line.Values = m.Vram.ToArray(); _vram.Value.Foreground = UiKit.LoadBrush(sn.GpuMemUsedPct, 80, 95);
        _ctemp.Value.Text = sn.CpuTempC is { } ct ? $"{ct:F0}°C{UiKit.TempWord(ct, 75, 85)}" : Loc.T("غير متاحة"); _ctemp.Line.Values = m.CpuTemp.ToArray(); _ctemp.Value.Foreground = UiKit.TempBrush(sn.CpuTempC, 75, 85);
        // the chart line follows the same traffic-light colour as the number: green/normal, amber/watch, red/danger
        Tint(_temp, _temp.Value.Foreground, true); Tint(_ctemp, _ctemp.Value.Foreground, true);
        Tint(_cpu, _cpu.Value.Foreground, false); Tint(_gpu, _gpu.Value.Foreground, false); Tint(_ram, _ram.Value.Foreground, false); Tint(_vram, _vram.Value.Foreground, false);
        Procs.Children.Clear();
        foreach (var p in sn.TopProcesses.Take(6))
        {
            var g = new Grid { Margin = new Thickness(0, 5, 0, 5) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(190) }); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            g.Children.Add(new TextBlock { Text = p.Name, Style = (Style)FindResource("H3"), TextWrapping = TextWrapping.NoWrap, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = Loc.LayoutRtl ? HorizontalAlignment.Right : HorizontalAlignment.Left });
            var bar = new ProgressBar { Value = Math.Min(100, p.CpuPct * 3), Maximum = 100, Margin = new Thickness(18, 0, 18, 0), Height = 6, VerticalAlignment = VerticalAlignment.Center }; Grid.SetColumn(bar, 1); g.Children.Add(bar);
            var pct = new TextBlock { Text = $"{p.CpuPct:F1}% · {p.RamMb:F0} MB", Style = (Style)FindResource("Small"), FlowDirection = FlowDirection.LeftToRight, TextWrapping = TextWrapping.NoWrap }; Grid.SetColumn(pct, 2); g.Children.Add(pct);
            Procs.Children.Add(g);
        }
    }
}
