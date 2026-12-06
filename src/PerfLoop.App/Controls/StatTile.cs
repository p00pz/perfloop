using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PerfLoop.App.Pages;
using PerfLoop.Core;

namespace PerfLoop.App.Controls;

/// <summary>Live card: name, one big number, one plain status word, and a tiny trend line. Nothing else.</summary>
public sealed class StatTile : Border
{
    private readonly TextBlock _value = new() { TextWrapping = TextWrapping.NoWrap }, _status = new() { FontSize = 13 }, _sub = new();
    private readonly DotBox _dot = new();
    private readonly Sparkline _trend = new() { Height = 34, Mini = true, FlowDirection = FlowDirection.LeftToRight };
    private readonly Border _chip = new() { CornerRadius = new CornerRadius(10), Padding = new Thickness(10, 2, 12, 3), HorizontalAlignment = HorizontalAlignment.Left };

    private sealed class DotBox : Border { public DotBox() { Width = 8; Height = 8; CornerRadius = new CornerRadius(4); VerticalAlignment = VerticalAlignment.Center; } }

    public StatTile(string title, string iconKey)
    {
        Style = (Style)Application.Current.FindResource("CardBox"); Padding = new Thickness(20, 18, 20, 16); CornerRadius = new CornerRadius(16);
        _value.Style = (Style)Application.Current.FindResource("Big"); _sub.Style = (Style)Application.Current.FindResource("Small");
        _status.Style = (Style)Application.Current.FindResource("H3"); _status.FontSize = 13; _status.LineHeight = 20; _status.Margin = new Thickness(8, 0, 0, 0);
        var chipRow = new StackPanel { Orientation = Orientation.Horizontal }; chipRow.Children.Add(_dot); chipRow.Children.Add(_status); _chip.Child = chipRow;
        var head = new StackPanel { Orientation = Orientation.Horizontal };
        head.Children.Add(UiKit.Icon(iconKey, UiKit.Res("Muted"), 18));
        head.Children.Add(new TextBlock { Text = title, Style = (Style)Application.Current.FindResource("H3"), Margin = new Thickness(10, 0, 0, 0), Foreground = UiKit.Res("Muted") });
        var s = new StackPanel(); s.Children.Add(head);
        _value.Margin = new Thickness(0, 12, 0, 6); s.Children.Add(_value);
        s.Children.Add(_chip);
        _sub.Margin = new Thickness(0, 8, 0, 8); _sub.MinHeight = 19; s.Children.Add(_sub);
        s.Children.Add(_trend);
        Child = s;
    }

    /// <summary>Gentle pulse + "reading…" text so the card never looks frozen before the first sensor sample.</summary>
    public void StartLoading()
    {
        _value.Text = "…"; _value.Foreground = UiKit.Res("Muted"); _sub.Text = Loc.T("جارٍ القراءة"); _sub.Foreground = UiKit.Res("Faint"); _status.Text = Loc.T("لحظة"); _status.Foreground = UiKit.Res("Muted");
        _dot.Background = UiKit.Res("Faint"); _chip.Background = new SolidColorBrush(Color.FromArgb(24, 255, 255, 255));
        BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0.5, 1, TimeSpan.FromMilliseconds(850)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever });
    }

    public void Set(string big, string sub, (UiKit.Level lvl, string text) st, IReadOnlyList<double>? history, Brush? subBrush = null)
    {
        if (HasAnimatedProperties) { BeginAnimation(OpacityProperty, null); Opacity = 1; }
        _value.Text = big; _sub.Text = sub; _status.Text = st.text;
        _sub.Foreground = subBrush ?? UiKit.Res("Faint");
        _value.Foreground = UiKit.Res("Fg");
        BorderBrush = st.lvl == UiKit.Level.Bad ? new SolidColorBrush(Color.FromArgb(150, 255, 92, 112)) : st.lvl == UiKit.Level.Warn ? new SolidColorBrush(Color.FromArgb(110, 255, 184, 77)) : UiKit.Res("Line");
        var b = UiKit.LevelBrush(st.lvl); _status.Foreground = b; _dot.Background = b;
        var c = ((SolidColorBrush)b).Color; _chip.Background = new SolidColorBrush(Color.FromArgb(34, c.R, c.G, c.B));
        _trend.Stroke = c; _trend.Values = history is { Count: >= 8 } ? history.ToArray() : null;   // a flat 2-point stub looks like a glitch, so wait for a real trend
    }
}
