namespace PerfLoop.Core.Tweaks;

public sealed record CleanScan(long Bytes, int Files);

/// <summary>
/// Temp-file cleanup (WinUtil "Temporary Files - Remove" idea). Only touches temp folders and only files older than a
/// day, so running installers/games are never hit. Shader caches are deliberately NOT cleaned: deleting them causes stutter.
/// </summary>
public sealed class TempCleaner
{
    private readonly string[] _roots; private readonly TimeSpan _minAge;
    public TempCleaner(IEnumerable<string>? roots = null, TimeSpan? minAge = null)
    {
        _roots = (roots ?? new[] { Path.GetTempPath(), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Temp") })
            .Where(Directory.Exists).ToArray();
        _minAge = minAge ?? TimeSpan.FromHours(24);
    }

    private IEnumerable<FileInfo> Candidates()
    {
        var opt = new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint };
        var cutoff = DateTime.UtcNow - _minAge;
        foreach (var r in _roots)
            foreach (var f in new DirectoryInfo(r).EnumerateFiles("*", opt))
            {
                bool ok; try { ok = f.LastWriteTimeUtc < cutoff && f.LastAccessTimeUtc < cutoff; } catch { ok = false; }
                if (ok) yield return f;
            }
    }

    public CleanScan Scan() { long b = 0; int n = 0; foreach (var f in Candidates()) { try { b += f.Length; n++; } catch { } } return new(b, n); }

    public CleanScan Clean()
    {
        long b = 0; int n = 0;
        foreach (var f in Candidates().ToList()) { try { var len = f.Length; f.Delete(); b += len; n++; } catch { /* in use / denied: skip */ } }
        foreach (var r in _roots)
            foreach (var d in Directory.EnumerateDirectories(r, "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint }).OrderByDescending(x => x.Length))
                try { if (!Directory.EnumerateFileSystemEntries(d).Any()) Directory.Delete(d); } catch { }
        return new(b, n);
    }
}
