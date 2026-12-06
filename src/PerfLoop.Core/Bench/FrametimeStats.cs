namespace PerfLoop.Core.Bench;

/// <summary>Frametime metrics following CapFrameX's definitions (MIT, CXWorld/CapFrameX FrametimeStatisticProvider).</summary>
public sealed record RunStats(
    int Frames, double DurationSec, double AvgFps, double P1Fps, double P01Fps,
    double Low1AvgFps, double Low01AvgFps, double StutterPct, double FrametimeStdDevMs, double DisplayLatencyMs = 0);

public static class FrametimeStats
{
    /// <summary>Frames longer than StutterFactor × the trailing moving average count as stutter (CapFrameX default factor: 2).</summary>
    public const double StutterFactor = 2.0;
    public const double StutterWindowMs = 1000.0;

    public static RunStats Compute(IReadOnlyList<double> frametimesMs)
    {
        if (frametimesMs.Count < 100) throw new ArgumentException("Need at least 100 frames for meaningful statistics.");
        var ft = frametimesMs.Where(x => x > 0 && !double.IsNaN(x)).ToArray();
        var total = ft.Sum();
        var sorted = ft.OrderBy(x => x).ToArray();

        double avgFps = 1000.0 * ft.Length / total;
        double p1 = 1000.0 / Quantile(sorted, 0.99);
        double p01 = 1000.0 / Quantile(sorted, 0.999);
        double low1 = 1000.0 / WorstAverage(sorted, 0.01);
        double low01 = 1000.0 / WorstAverage(sorted, 0.001);
        double mean = total / ft.Length;
        double sd = Math.Sqrt(ft.Sum(x => (x - mean) * (x - mean)) / (ft.Length - 1));
        return new RunStats(ft.Length, total / 1000.0, avgFps, p1, p01, low1, low01, StutterTimePct(ft), sd);
    }

    /// <summary>Linear-interpolated quantile of an ascending-sorted array.</summary>
    public static double Quantile(double[] sortedAsc, double q)
    {
        var pos = q * (sortedAsc.Length - 1);
        int lo = (int)Math.Floor(pos), hi = (int)Math.Ceiling(pos);
        return sortedAsc[lo] + (sortedAsc[hi] - sortedAsc[lo]) * (pos - lo);
    }

    /// <summary>Mean frametime of the slowest <paramref name="fraction"/> of frames (at least 1 frame).</summary>
    public static double WorstAverage(double[] sortedAsc, double fraction)
    {
        int n = Math.Max(1, (int)Math.Ceiling(sortedAsc.Length * fraction));
        double s = 0; for (int i = sortedAsc.Length - n; i < sortedAsc.Length; i++) s += sortedAsc[i];
        return s / n;
    }

    /// <summary>Share of total time spent in frames that exceed StutterFactor × trailing-window average.</summary>
    public static double StutterTimePct(double[] ft)
    {
        double winSum = 0, stutterTime = 0, total = 0; int start = 0;
        for (int i = 0; i < ft.Length; i++)
        {
            while (winSum > StutterWindowMs && start < i) winSum -= ft[start++];
            int cnt = i - start;
            double trailingAvg = cnt > 0 ? winSum / cnt : ft[i];
            if (ft[i] > StutterFactor * trailingAvg) stutterTime += ft[i];
            total += ft[i]; winSum += ft[i];
        }
        return 100.0 * stutterTime / total;
    }
}
