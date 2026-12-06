using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PerfLoop.App.Controls;

/// <summary>Circular score gauge (0-100).</summary>
public sealed class RingGauge : FrameworkElement
{
    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(nameof(Value), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ArcBrushProperty = DependencyProperty.Register(nameof(ArcBrush), typeof(Brush), typeof(RingGauge),
        new FrameworkPropertyMetadata(Brushes.LimeGreen, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(RingGauge),
        new FrameworkPropertyMetadata(14.0, FrameworkPropertyMetadataOptions.AffectsRender));

    public double Value { get => (double)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
    public Brush ArcBrush { get => (Brush)GetValue(ArcBrushProperty); set => SetValue(ArcBrushProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }

    public void AnimateTo(double v) => BeginAnimation(ValueProperty, new DoubleAnimation(v, TimeSpan.FromMilliseconds(900)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight), r = size / 2 - Thickness / 2;
        if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(0x22, 0x28, 0x39)), Thickness), c, r, r);
        double v = Math.Clamp(Value, 0, 100);
        if (v <= 0.1) return;
        double ang = v / 100 * 359.99 * Math.PI / 180;
        var start = new Point(c.X, c.Y - r);
        var end = new Point(c.X + r * Math.Sin(ang), c.Y - r * Math.Cos(ang));
        var g = new StreamGeometry();
        using (var ctx = g.Open()) { ctx.BeginFigure(start, false, false); ctx.ArcTo(end, new Size(r, r), 0, ang > Math.PI, SweepDirection.Clockwise, true, false); }
        g.Freeze();
        dc.DrawGeometry(null, new Pen(ArcBrush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
    }
}

/// <summary>Live line chart. Newest value on the right.</summary>
public sealed class Sparkline : FrameworkElement
{
    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(nameof(Values), typeof(IReadOnlyList<double>), typeof(Sparkline),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty StrokeProperty = DependencyProperty.Register(nameof(Stroke), typeof(Color), typeof(Sparkline),
        new FrameworkPropertyMetadata(Color.FromRgb(0x2E, 0xE6, 0xA6), FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty MaxProperty = DependencyProperty.Register(nameof(Max), typeof(double), typeof(Sparkline),
        new FrameworkPropertyMetadata(100.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public const int Capacity = 60;
    /// <summary>False for the tiny trend lines inside cards (no grid, no fill).</summary>
    public bool Mini { get; set; }

    public IReadOnlyList<double>? Values { get => (IReadOnlyList<double>?)GetValue(ValuesProperty); set => SetValue(ValuesProperty, value); }
    public Color Stroke { get => (Color)GetValue(StrokeProperty); set => SetValue(StrokeProperty, value); }
    public double Max { get => (double)GetValue(MaxProperty); set => SetValue(MaxProperty, value); }

    protected override void OnRender(DrawingContext dc)
    {
        double w = ActualWidth, h = ActualHeight;
        var grid = new Pen(new SolidColorBrush(Color.FromRgb(0x1D, 0x23, 0x31)), 1);
        if (!Mini) for (int i = 1; i < 4; i++) dc.DrawLine(grid, new Point(0, h * i / 4), new Point(w, h * i / 4));
        var v = Values; if (v is null || v.Count < 2 || w <= 0) return;
        double step = w / (Capacity - 1), x0 = w - (v.Count - 1) * step;
        Point P(int i) => new(x0 + i * step, h - 2 - Math.Clamp(v[i] / Max, 0, 1) * (h - 4));
        var line = new StreamGeometry(); var area = new StreamGeometry();
        using (var c = line.Open()) { c.BeginFigure(P(0), false, false); for (int i = 1; i < v.Count; i++) c.LineTo(P(i), true, true); }
        using (var c = area.Open()) { c.BeginFigure(new Point(P(0).X, h), true, true); for (int i = 0; i < v.Count; i++) c.LineTo(P(i), true, false); c.LineTo(new Point(P(v.Count - 1).X, h), true, false); }
        line.Freeze(); area.Freeze();
        var fill = new LinearGradientBrush(Color.FromArgb(70, Stroke.R, Stroke.G, Stroke.B), Color.FromArgb(0, Stroke.R, Stroke.G, Stroke.B), 90);
        dc.DrawGeometry(fill, null, area);
        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Stroke), 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, line);
    }
}

/// <summary>Rotating arc used while the app is working (startup scan, busy overlay). Animates only while visible.</summary>
public sealed class Spinner : FrameworkElement
{
    public static readonly DependencyProperty AngleProperty = DependencyProperty.Register(nameof(Angle), typeof(double), typeof(Spinner),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ThicknessProperty = DependencyProperty.Register(nameof(Thickness), typeof(double), typeof(Spinner),
        new FrameworkPropertyMetadata(6.0, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ArcBrushProperty = DependencyProperty.Register(nameof(ArcBrush), typeof(Brush), typeof(Spinner),
        new FrameworkPropertyMetadata(Brushes.LimeGreen, FrameworkPropertyMetadataOptions.AffectsRender));
    public static readonly DependencyProperty ShowTrackProperty = DependencyProperty.Register(nameof(ShowTrack), typeof(bool), typeof(Spinner),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.AffectsRender));
    public double Angle { get => (double)GetValue(AngleProperty); set => SetValue(AngleProperty, value); }
    public double Thickness { get => (double)GetValue(ThicknessProperty); set => SetValue(ThicknessProperty, value); }
    public Brush ArcBrush { get => (Brush)GetValue(ArcBrushProperty); set => SetValue(ArcBrushProperty, value); }
    public bool ShowTrack { get => (bool)GetValue(ShowTrackProperty); set => SetValue(ShowTrackProperty, value); }

    public Spinner() { IsVisibleChanged += (_, _) => Sync(); Loaded += (_, _) => Sync(); Unloaded += (_, _) => BeginAnimation(AngleProperty, null); }

    private void Sync()
    {
        if (IsVisible && IsLoaded)
            BeginAnimation(AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromSeconds(1.15)) { RepeatBehavior = RepeatBehavior.Forever });
        else BeginAnimation(AngleProperty, null);
    }

    protected override void OnRender(DrawingContext dc)
    {
        double size = Math.Min(ActualWidth, ActualHeight), r = size / 2 - Thickness / 2;
        if (r <= 0) return;
        var c = new Point(ActualWidth / 2, ActualHeight / 2);
        if (ShowTrack) dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromRgb(0x22, 0x28, 0x39)), Thickness), c, r, r);
        double a0 = (Angle - 90) * Math.PI / 180, sweep = 110 * Math.PI / 180;
        Point At(double a) => new(c.X + r * Math.Cos(a), c.Y + r * Math.Sin(a));
        var g = new StreamGeometry();
        using (var ctx = g.Open()) { ctx.BeginFigure(At(a0), false, false); ctx.ArcTo(At(a0 + sweep), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false); }
        g.Freeze();
        dc.DrawGeometry(null, new Pen(ArcBrush, Thickness) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, g);
    }
}
