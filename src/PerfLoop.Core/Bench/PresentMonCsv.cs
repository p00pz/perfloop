using System.Globalization;

namespace PerfLoop.Core.Bench;

/// <summary>Reads frametimes (ms) from a PresentMon CSV (1.x "MsBetweenPresents", 2.x "FrameTime"/"msBetweenPresents").</summary>
public static class PresentMonCsv
{
    private static readonly string[] Candidates = { "MsBetweenPresents", "msBetweenPresents", "FrameTime", "frameTime" };

    /// <summary>Mean MsUntilDisplayed (frame handed to the OS -> on screen). 0 when the column is absent or all "NA" (e.g. some windowed modes).</summary>
    public static double ReadDisplayLatency(string path)
    {
        using var r = new StreamReader(path);
        var cols = (r.ReadLine() ?? "").Split(',').Select(c => c.Trim().Trim('"')).ToList();
        int idx = cols.FindIndex(c => c.Equals("MsUntilDisplayed", StringComparison.OrdinalIgnoreCase));
        if (idx < 0) return 0;
        double sum = 0; int n = 0; string? line;
        while ((line = r.ReadLine()) != null)
        {
            var p = line.Split(',');
            if (p.Length > idx && double.TryParse(p[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0) { sum += v; n++; }
        }
        return n < 50 ? 0 : sum / n;
    }

    public static List<double> ReadFrametimes(string path)
    {
        using var r = new StreamReader(path);
        var header = r.ReadLine() ?? throw new InvalidDataException("Empty CSV");
        var cols = header.Split(',').Select(c => c.Trim().Trim('"')).ToList();
        int idx = Candidates.Select(cand => cols.FindIndex(c => c.Equals(cand, StringComparison.OrdinalIgnoreCase))).FirstOrDefault(i => i >= 0, -1); // priority order
        if (idx < 0) throw new InvalidDataException("No frametime column in: " + header);
        var list = new List<double>();
        string? line;
        while ((line = r.ReadLine()) != null)
        {
            var parts = line.Split(',');
            if (parts.Length > idx && double.TryParse(parts[idx], NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v > 0)
                list.Add(v);
        }
        return list;
    }
}
