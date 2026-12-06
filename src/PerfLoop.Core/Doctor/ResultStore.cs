using System.Text.Json;

namespace PerfLoop.Core.Doctor;

/// <summary>What the doctor really changed last time (measured numbers), kept so the home page can show real proof, not just promises.</summary>
public sealed record SavedResult(DateTime At, List<string> Lines, double RamBeforeMb, double RamAfterMb, int ProcsBefore, int ProcsAfter);

public static class ResultStore
{
    /// <summary>Tests and screenshots point this at a temp file so they never touch the user's real history.</summary>
    public static string? PathOverride;
    private static string FilePath => PathOverride ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PerfLoop", "last-result.json");

    public static void Save(SavedResult r)
    {
        try { Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!); File.WriteAllText(FilePath, JsonSerializer.Serialize(r)); } catch { /* proof is nice-to-have, never fatal */ }
    }

    public static SavedResult? Load()
    {
        try { return File.Exists(FilePath) ? JsonSerializer.Deserialize<SavedResult>(File.ReadAllText(FilePath)) : null; } catch { return null; }
    }
}
