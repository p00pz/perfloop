using PerfLoop.Core;
namespace PerfLoop.Core.Bench;

public enum Verdict { Improved, NoSignificantChange, Regressed }

public sealed record MetricDelta(string Name, double Before, double After, double Pct, bool HigherIsBetter);
public sealed record Comparison(Verdict Verdict, double NoiseThresholdPct, IReadOnlyList<MetricDelta> Deltas, string Summary, bool Preliminary);

/// <summary>
/// Decides whether a tweak set helped. The noise floor comes from run-to-run variation of the baseline
/// (coefficient of variation), never below <see cref="MinThresholdPct"/>, so noise isn't sold as a gain.
/// </summary>
public static class BenchComparer
{
    /// <summary>
    /// Floor for "real change". In-game benchmark runs of the same scene typically vary by roughly 1-3% run to run, so with
    /// fewer than 3 runs per side we cannot estimate that noise and demand a bigger gap before claiming anything.
    /// </summary>
    public static double FloorPct(int runsPerSide) => runsPerSide >= 3 ? 2.0 : runsPerSide == 2 ? 3.0 : 4.0;

    public static Comparison Compare(IReadOnlyList<RunStats> before, IReadOnlyList<RunStats> after)
    {
        if (before.Count == 0 || after.Count == 0) throw new ArgumentException("Need at least one run on each side.");

        double Mean(IEnumerable<RunStats> r, Func<RunStats, double> f) => r.Average(f);
        int n = Math.Min(before.Count, after.Count);
        var noise = FloorPct(n);
        foreach (var side in new[] { before, after })
        { noise = Math.Max(noise, 2 * CvPct(side, s => s.P1Fps)); noise = Math.Max(noise, 2 * CvPct(side, s => s.AvgFps)); }

        var defs = new (string, Func<RunStats, double>, bool)[]
        {
            ("Avg FPS", s => s.AvgFps, true), ("P1 FPS", s => s.P1Fps, true), ("P0.1 FPS", s => s.P01Fps, true),
            ("1% low avg", s => s.Low1AvgFps, true), ("Stutter %", s => s.StutterPct, false), ("Display latency ms", s => s.DisplayLatencyMs, false),
        };
        // latency only compared when every run on both sides actually reported it
        if (before.Any(r => r.DisplayLatencyMs <= 0) || after.Any(r => r.DisplayLatencyMs <= 0)) defs = defs.Where(d => d.Item1 != "Display latency ms").ToArray();
        var deltas = defs.Select(d =>
        {
            double b = Mean(before, d.Item2), a = Mean(after, d.Item2);
            return new MetricDelta(d.Item1, b, a, b == 0 ? 0 : 100 * (a - b) / b, d.Item3);
        }).ToList();

        // "gain" is signed so that positive always means better
        double Gain(MetricDelta m) => m.HigherIsBetter ? m.Pct : -m.Pct;
        var key = deltas.Where(d => d.Name is "Avg FPS" or "P1 FPS" or "1% low avg").ToList();
        bool anyWin = key.Any(d => Gain(d) >= noise);
        bool anyLoss = key.Any(d => Gain(d) <= -noise);

        var verdict = anyLoss ? Verdict.Regressed : anyWin ? Verdict.Improved : Verdict.NoSignificantChange;
        string summary = verdict switch
        {
            Verdict.Improved => Loc.F("تحسّن فعلي (أعلى من حد الضجيج ±{0:F1}%).", noise),
            Verdict.Regressed => Loc.F("تراجع (أكثر من ±{0:F1}%) — يُنصح بالتراجع عن التغييرات.", noise),
            _ => Loc.F("لا فرق يتجاوز الضجيج ±{0:F1}% — لا نَعِد بتحسين لم نقِسه.", noise)
        };
        return new Comparison(verdict, noise, deltas, summary, n < 3);
    }

    private static double CvPct(IReadOnlyList<RunStats> runs, Func<RunStats, double> f)
    {
        if (runs.Count < 2) return 0;
        var v = runs.Select(f).ToArray(); var m = v.Average();
        var sd = Math.Sqrt(v.Sum(x => (x - m) * (x - m)) / (v.Length - 1));
        return m == 0 ? 0 : 100 * sd / m;
    }
}
