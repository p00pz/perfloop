using System.Windows;
using System.Windows.Controls;
using PerfLoop.Core;

namespace PerfLoop.App.Services;

/// <summary>
/// Translates the text that lives in XAML (text built in code already goes through Loc.T).
/// WPF only raises Loaded for elements that subscribed to it, so we hook the window and the pages (which do) and walk their logical tree once.
/// </summary>
public static class LocUi
{
    public static void Install()
    {
        EventManager.RegisterClassHandler(typeof(FrameworkElement), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
        {
            if (s is Window or UserControl) TranslateTree((FrameworkElement)s);
        }));
    }

    public static bool HasArabic(string? s) { if (s is null) return false; foreach (var c in s) if (c >= '\u0600' && c <= '\u06FF') return true; return false; }

    /// <summary>Translate this element and everything below it (idempotent: translated text is no longer a key).</summary>
    public static void TranslateTree(DependencyObject root)
    {
        if (Loc.IsArabic) return;
        Translate(root);
        foreach (var child in LogicalTreeHelper.GetChildren(root))
            if (child is DependencyObject d) TranslateTree(d);
    }

    private static void Translate(DependencyObject o)
    {
        switch (o)
        {
            case TextBlock tb:
                if (HasArabic(tb.Text)) tb.Text = Loc.T(tb.Text)!;
                break;
            case ContentControl cc:
                if (cc.Content is string c && HasArabic(c)) cc.Content = Loc.T(c);
                break;
        }
        if (o is FrameworkElement fe && fe.ToolTip is string t && HasArabic(t)) fe.ToolTip = Loc.T(t);
    }
}

/// <summary>
/// Layout direction follows the DEVICE, but every piece of text keeps its own reading direction, so punctuation and mixed English/Arabic read correctly.
/// Arabic text gets a right-to-left text flow, anything else left-to-right. Applied through the implicit TextBlock style; a direction set on purpose on an element wins.
/// </summary>
public sealed class TextDirConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type t, object? p, System.Globalization.CultureInfo c) =>
        value is string s && s.Length > 0 ? (LocUi.HasArabic(s) ? FlowDirection.RightToLeft : FlowDirection.LeftToRight) : (Loc.LayoutRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight);
    public object ConvertBack(object? v, Type t, object? p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}

/// <summary>When the text direction differs from the layout direction, keep the text on the device's side (WPF alignment is flow-relative: Right = trailing edge).</summary>
public sealed class TextAlignConverter : System.Windows.Data.IValueConverter
{
    public object Convert(object? value, Type t, object? p, System.Globalization.CultureInfo c) =>
        value is string s && s.Length > 0 && LocUi.HasArabic(s) != Loc.LayoutRtl ? TextAlignment.Right : TextAlignment.Left;
    public object ConvertBack(object? v, Type t, object? p, System.Globalization.CultureInfo c) => throw new NotSupportedException();
}
