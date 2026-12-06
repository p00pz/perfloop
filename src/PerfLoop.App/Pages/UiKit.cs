using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using PerfLoop.Core;

namespace PerfLoop.App.Pages;

public static class UiKit
{
    public static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
    public static Geometry Geo(string key) => (Geometry)Application.Current.FindResource(key);

    public enum Level { Good, Warn, Bad, None }
    public static Brush LevelBrush(Level l) => Res(l switch { Level.Good => "Good", Level.Warn => "Warn", Level.Bad => "Bad", _ => "Faint" });

    // One plain vocabulary everywhere: هادئ / تمام / مشغول / مضغوط (and ساخن for heat). No jargon, no "comfortable".
    public static (Level, string) Cpu(double? load, double? temp = null) => temp switch
    { >= 90 => (Level.Bad, Loc.T("حرارة خطيرة")), >= 82 => (Level.Warn, Loc.T("ساخن")), _ => load switch { null => (Level.None, "—"), < 8 => (Level.Good, Loc.T("هادئ")), < 70 => (Level.Good, Loc.T("تمام")), < 90 => (Level.Warn, Loc.T("مشغول")), _ => (Level.Bad, Loc.T("مضغوط")) } };
    public static (Level, string) Gpu(double? load, double? temp) => temp is >= 88 ? (Level.Bad, Loc.T("حرارة خطيرة")) : temp is >= 83 ? (Level.Warn, Loc.T("ساخن")) : load switch { null => (Level.None, "—"), < 8 => (Level.Good, Loc.T("هادئ")), < 90 => (Level.Good, Loc.T("تمام")), _ => (Level.Good, Loc.T("شغّال بكامل قوته")) };
    public static (Level, string) Ram(double? p) => p switch { null => (Level.None, "—"), < 70 => (Level.Good, Loc.T("تمام")), < 85 => (Level.Warn, Loc.T("شبه ممتلئة")), _ => (Level.Bad, Loc.T("ممتلئة")) };
    public static (Level, string) Disk(double? p) => p switch { null => (Level.None, "—"), < 8 => (Level.Good, Loc.T("هادئ")), < 60 => (Level.Good, Loc.T("تمام")), < 90 => (Level.Warn, Loc.T("مشغول")), _ => (Level.Bad, Loc.T("مضغوط")) };

    /// <summary>Green/amber/red by how hot a chip is.</summary>
    public static Brush TempBrush(double? t, double warn = 75, double bad = 85) => Res(t is null ? "Faint" : t >= bad ? "Bad" : t >= warn ? "Warn" : "Good");
    public static string TempWord(double? t, double warn = 75, double bad = 85) => t is null ? "" : t >= bad ? Loc.T(" — خطيرة") : t >= warn ? Loc.T(" — ساخنة") : Loc.T(" — تمام");

    /// <summary>Arabic counted noun: 1 / 2 / 3-10 / 11+ (e.g. تحسين واحد، تحسينان، 5 تحسينات، 12 تحسيناً).</summary>
    public static string Plural(int n, string one, string two, string few, string many) => !Loc.IsArabic ? (n switch { 0 => "no " + few, 1 => one, _ => $"{n} {few}" }) : n switch { 0 => Loc.T("لا ") + few.Split(' ').Last(), 1 => one, 2 => two, <= 10 => $"{n} {few}", _ => $"{n} {many}" };
    public static Brush LoadBrush(double? v, double warn = 70, double bad = 90) => Res(v is null ? "Faint" : v >= bad ? "Bad" : v >= warn ? "Warn" : "Good");

    public static Path Icon(string key, Brush stroke, double size = 20, double thick = 1.8) => new()
    { Data = Geo(key), FlowDirection = FlowDirection.LeftToRight, Stroke = stroke, StrokeThickness = thick, Width = size, Height = size, Stretch = Stretch.Uniform, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };

    public static string Bytes(long b) => b switch { < 1024 => b + " B", < 1048576 => (b / 1024.0).ToString("F0") + " KB", < 1073741824 => (b / 1048576.0).ToString("F1") + " MB", _ => (b / 1073741824.0).ToString("F2") + " GB" };
}
