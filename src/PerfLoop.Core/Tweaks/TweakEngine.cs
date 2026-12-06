using System.Diagnostics;
using System.Text.Json;
using Microsoft.Win32;

namespace PerfLoop.Core.Tweaks;

/// <summary>Applies tweaks and journals the previous state so every change can be undone exactly.</summary>
public sealed class TweakEngine
{
    private readonly string _journalPath;
    private readonly object _lock = new();
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public TweakEngine(string? journalPath = null)
    {
        _journalPath = journalPath ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PerfLoop", "journal.json");
        Directory.CreateDirectory(Path.GetDirectoryName(_journalPath)!);
    }

    // ---------- registry helpers ----------
    internal static (RegistryKey hive, string sub) SplitPath(string path)
    {
        var i = path.IndexOf(":\\", StringComparison.Ordinal);
        var hive = path[..i].ToUpperInvariant();
        var sub = path[(i + 2)..];
        return (hive switch
        {
            "HKCU" => Registry.CurrentUser, "HKLM" => Registry.LocalMachine,
            _ => throw new ArgumentException($"Unsupported hive in {path}")
        }, sub);
    }

    private static RegistryValueKind KindOf(string type) => type.ToLowerInvariant() switch
    {
        "dword" => RegistryValueKind.DWord, "qword" => RegistryValueKind.QWord, "string" => RegistryValueKind.String,
        "expandstring" => RegistryValueKind.ExpandString, "binary" => RegistryValueKind.Binary,
        _ => throw new ArgumentException("Unknown registry type " + type)
    };

    private static object Parse(RegistryValueKind k, string v) => k switch
    {
        RegistryValueKind.DWord => unchecked((int)long.Parse(v)),
        RegistryValueKind.QWord => long.Parse(v),
        RegistryValueKind.Binary => Convert.FromBase64String(v),
        _ => v
    };

    private static string Format(object data, RegistryValueKind k) => k == RegistryValueKind.Binary
        ? Convert.ToBase64String((byte[])data) : Convert.ToString(data, System.Globalization.CultureInfo.InvariantCulture) ?? "";

    private static RegUndo Capture(RegistryOp op)
    {
        var (hive, sub) = SplitPath(op.Path);
        using var key = hive.OpenSubKey(sub);
        var val = key?.GetValue(op.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (val is null) return new RegUndo { Path = op.Path, Name = op.Name, Existed = false };
        var kind = key!.GetValueKind(op.Name);
        return new RegUndo { Path = op.Path, Name = op.Name, Existed = true, Kind = kind.ToString(), Data = Format(val, kind) };
    }

    private static void WriteReg(RegistryOp op)
    {
        var (hive, sub) = SplitPath(op.Path);
        if (op.Value == RegistryOp.RemoveEntry)
        {
            using var k = hive.OpenSubKey(sub, true);
            k?.DeleteValue(op.Name, false);
            return;
        }
        using var key = hive.CreateSubKey(sub, true);
        var kind = KindOf(op.Type);
        key.SetValue(op.Name, kind == RegistryValueKind.DWord ? (object)unchecked((int)long.Parse(op.Value)) : Parse(kind, op.Value), kind);
    }

    private static void RestoreReg(RegUndo u)
    {
        var (hive, sub) = SplitPath(u.Path);
        if (!u.Existed) { using var k = hive.OpenSubKey(sub, true); k?.DeleteValue(u.Name, false); return; }
        var kind = Enum.Parse<RegistryValueKind>(u.Kind);
        using var key = hive.CreateSubKey(sub, true);
        key.SetValue(u.Name, kind == RegistryValueKind.DWord ? (object)unchecked((int)long.Parse(u.Data)) : Parse(kind, u.Data), kind);
    }

    public static bool RegMatches(RegistryOp op)
    {
        var (hive, sub) = SplitPath(op.Path);
        using var key = hive.OpenSubKey(sub);
        var val = key?.GetValue(op.Name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (op.Value == RegistryOp.RemoveEntry) return val is null;
        if (val is null) return false;
        var kind = key!.GetValueKind(op.Name);
        return string.Equals(Format(val, kind), op.Value, StringComparison.OrdinalIgnoreCase);
    }

    // ---------- services (via registry for reads, sc.exe for live changes) ----------
    internal static string? ReadStartup(string name)
    {
        using var k = Registry.LocalMachine.OpenSubKey($@"SYSTEM\CurrentControlSet\Services\{name}");
        if (k?.GetValue("Start") is not int start) return null;
        var delayed = k.GetValue("DelayedAutostart") is int d && d == 1;
        return start switch { 2 => delayed ? "AutomaticDelayedStart" : "Automatic", 3 => "Manual", 4 => "Disabled", _ => "Other" };
    }

    internal static void SetStartup(string name, string startup)
    {
        var mode = startup switch
        {
            "Automatic" => "auto", "AutomaticDelayedStart" => "delayed-auto", "Manual" => "demand", "Disabled" => "disabled",
            _ => throw new ArgumentException("Unsupported startup type " + startup)
        };
        Run("sc.exe", $"config \"{name}\" start= {mode}");
    }

    // ---------- power plan ----------
    public static string? ActivePowerScheme()
    {
        var (_, o) = Run("powercfg.exe", "/getactivescheme");
        var m = System.Text.RegularExpressions.Regex.Match(o, "[0-9a-fA-F]{8}(-[0-9a-fA-F]{4}){3}-[0-9a-fA-F]{12}");
        return m.Success ? m.Value.ToLowerInvariant() : null;
    }

    private static readonly string[] AllowedExe = { "powercfg.exe" };
    private static void CheckCmd(string exe) { if (!AllowedExe.Contains(exe, StringComparer.OrdinalIgnoreCase)) throw new InvalidOperationException("Command not allowed: " + exe); }

    private static (int code, string output) Run(string exe, string args)
    {
        var psi = new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        using var p = Process.Start(psi)!;
        var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, o);
    }

    // ---------- public API ----------
    public bool IsApplied(Tweak t) =>
        t.Registry.All(RegMatches)
        && t.Services.All(s => string.Equals(ReadStartup(s.Name) ?? s.Startup, s.Startup, StringComparison.OrdinalIgnoreCase))
        && (t.PowerScheme is null || string.Equals(ActivePowerScheme(), t.PowerScheme, StringComparison.OrdinalIgnoreCase));

    public bool IsJournaled(string tweakId) { lock (_lock) return ReadJournal().Any(r => r.TweakId == tweakId); }
    public IReadOnlyList<UndoRecord> Journal() { lock (_lock) return ReadJournal(); }

    public enum RestoreResult { Created, RecentExists, Failed }

    /// <summary>
    /// Makes sure a restore point from the last 24h exists. Windows silently skips creation inside 24h and the whole feature
    /// can be switched off ("System Protection"), so we verify by reading the restore points back instead of trusting the exit code.
    /// </summary>
    public static RestoreResult EnsureRestorePoint(string description = "PerfLoop")
    {
        const string probe = "$l=(Get-ComputerRestorePoint -ErrorAction SilentlyContinue | Sort-Object SequenceNumber | Select-Object -Last 1); if($l){[Management.ManagementDateTimeConverter]::ToDateTime($l.CreationTime).ToUniversalTime().ToString('o')}";
        DateTime? Latest() { var (_, o) = Run("powershell.exe", "-NoProfile -Command \"" + probe + "\""); return DateTime.TryParse(o.Trim(), null, System.Globalization.DateTimeStyles.RoundtripKind, out var d) ? d : null; }
        var before = Latest();
        if (before is { } b && DateTime.UtcNow - b < TimeSpan.FromHours(24)) return RestoreResult.RecentExists;
        Run("powershell.exe", $"-NoProfile -Command \"Checkpoint-Computer -Description '{description}' -RestorePointType MODIFY_SETTINGS -ErrorAction SilentlyContinue\"");
        var after = Latest();
        return after is { } a && DateTime.UtcNow - a < TimeSpan.FromMinutes(10) ? RestoreResult.Created : RestoreResult.Failed;
    }

    [Obsolete("Use EnsureRestorePoint: exit codes do not prove a restore point exists.")]
    public static bool TryCreateRestorePoint(string description = "PerfLoop") => EnsureRestorePoint(description) != RestoreResult.Failed;

    public UndoRecord Apply(Tweak t)
    {
        lock (_lock)
        {
            var journal = ReadJournal();
            if (journal.Any(r => r.TweakId == t.Id)) throw new InvalidOperationException($"{t.Id} is already applied by PerfLoop; revert first.");

            var rec = new UndoRecord { TweakId = t.Id };
            foreach (var r in t.Registry) rec.Registry.Add(Capture(r));
            foreach (var s in t.Services)
            {
                var cur = ReadStartup(s.Name);
                rec.Services.Add(new SvcUndo { Name = s.Name, Existed = cur is not null, Startup = cur ?? "" });
            }
            if (t.PowerScheme is not null) rec.PreviousPowerScheme = ActivePowerScheme();
            // a command is only undone if WE ran it: when the system was already in the target state (the user, or another tool, did it first) the original state IS the applied state
            foreach (var c in t.Commands) CheckCmd(c.Exe);
            bool already = t.Commands.Count > 0 && (t.Registry.Count + t.Services.Count > 0 || t.PowerScheme is not null) && IsApplied(t);
            if (!already) foreach (var c in t.Commands) rec.Commands.Add(new CmdUndo { Exe = c.Exe, Args = c.UndoArgs });

            // journal BEFORE touching the system so a crash mid-way is still recoverable
            journal.Add(rec); WriteJournal(journal);
            try
            {
                foreach (var r in t.Registry) WriteReg(r);
                foreach (var s in t.Services) if (ReadStartup(s.Name) is not null) SetStartup(s.Name, s.Startup);
                if (t.PowerScheme is not null)
                {
                    var (code, o) = Run("powercfg.exe", $"/setactive {t.PowerScheme}");
                    if (code != 0) throw new InvalidOperationException("powercfg failed: " + o.Trim());
                }
                if (!already) foreach (var c in t.Commands) { var (cc, co) = Run(c.Exe, c.ApplyArgs); if (cc != 0) throw new InvalidOperationException($"{c.Exe} failed: {co.Trim()}"); }
                RefreshLiveSettings(t.Registry.Select(r => r.Path));
                // never trust "no exception" alone: read the system back and make sure the change really landed, otherwise undo and say so
                if (!IsApplied(t)) throw new InvalidOperationException(Loc.T("ويندوز ما قبل التغيير فرجّعنا كل شيء كما كان"));
            }
            catch { RevertRecord(rec); journal.Remove(rec); WriteJournal(journal); throw; }
            return rec;
        }
    }

    /// <summary>
    /// For a tweak we applied earlier whose values Windows (an update, another tool) changed back: write the target values again.
    /// The journal is untouched, so the ORIGINAL state we recorded is still what undo restores. Returns true when the system matches again.
    /// </summary>
    public bool Reassert(Tweak t)
    {
        lock (_lock)
        {
            if (!ReadJournal().Any(r => r.TweakId == t.Id)) return false;
            try
            {
                foreach (var r in t.Registry) WriteReg(r);
                foreach (var s in t.Services) if (ReadStartup(s.Name) is not null) SetStartup(s.Name, s.Startup);
                if (t.PowerScheme is not null && !string.Equals(ActivePowerScheme(), t.PowerScheme, StringComparison.OrdinalIgnoreCase)) Run("powercfg.exe", $"/setactive {t.PowerScheme}");
                RefreshLiveSettings(t.Registry.Select(r => r.Path));
            }
            catch { return false; }
            return IsApplied(t);
        }
    }

    public void Revert(string tweakId)
    {
        lock (_lock)
        {
            var journal = ReadJournal();
            int idx = journal.FindLastIndex(r => r.TweakId == tweakId);
            if (idx < 0) throw new KeyNotFoundException(tweakId);
            var rec = journal[idx];
            var later = journal.Skip(idx + 1).ToList();

            // Overlap safety: if a tweak applied AFTER this one touched the same resource, the system currently holds THAT tweak's
            // value. Reverting now must not clobber it; instead hand our original state to the later record so it restores it on its own revert.
            foreach (var u in rec.Registry.ToList())
            {
                var l = later.SelectMany(x => x.Registry).FirstOrDefault(x => x.Path.Equals(u.Path, StringComparison.OrdinalIgnoreCase) && x.Name.Equals(u.Name, StringComparison.OrdinalIgnoreCase));
                if (l is null) continue;
                l.Existed = u.Existed; l.Kind = u.Kind; l.Data = u.Data; rec.Registry.Remove(u);
            }
            foreach (var u in rec.Services.ToList())
            {
                var l = later.SelectMany(x => x.Services).FirstOrDefault(x => x.Name.Equals(u.Name, StringComparison.OrdinalIgnoreCase));
                if (l is null) continue;
                l.Existed = u.Existed; l.Startup = u.Startup; rec.Services.Remove(u);
            }
            if (rec.PreviousPowerScheme is not null)
            {
                var l = later.FirstOrDefault(x => x.PreviousPowerScheme is not null);
                if (l is not null) { l.PreviousPowerScheme = rec.PreviousPowerScheme; rec.PreviousPowerScheme = null; }
            }

            RevertRecord(rec);
            journal.RemoveAt(idx); WriteJournal(journal);
        }
    }

    public void RevertAll() { foreach (var id in Journal().Select(r => r.TweakId).Reverse().ToList()) Revert(id); }

    private static void RevertRecord(UndoRecord rec)
    {
        foreach (var u in rec.Registry) RestoreReg(u);
        foreach (var s in rec.Services) if (s.Existed) SetStartup(s.Name, s.Startup);
        if (rec.PreviousPowerScheme is not null) Run("powercfg.exe", $"/setactive {rec.PreviousPowerScheme}");
        foreach (var c in rec.Commands) { CheckCmd(c.Exe); Run(c.Exe, c.Args); }
        RefreshLiveSettings(rec.Registry.Select(r => r.Path));
    }

    private static void RefreshLiveSettings(IEnumerable<string> paths)
    {
        if (paths.Any(p => p.StartsWith(@"HKCU:\Control Panel\Mouse", StringComparison.OrdinalIgnoreCase))) { try { SystemFacts.ApplyMouseSettingsNow(); } catch { } }
    }

    private List<UndoRecord> ReadJournal() =>
        File.Exists(_journalPath) ? JsonSerializer.Deserialize<List<UndoRecord>>(File.ReadAllText(_journalPath)) ?? new() : new();

    private void WriteJournal(List<UndoRecord> j)
    {
        var tmp = _journalPath + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(j, Json));
        File.Move(tmp, _journalPath, true);
    }
}
