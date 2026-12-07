using System.Diagnostics;
using System.Management;
using Microsoft.Win32;
using PerfLoop.Core.Diagnostics;
using PerfLoop.Core.Sensors;
using PerfLoop.Core;

namespace PerfLoop.Core.Doctor;

public enum DriveKind { Unknown, Ssd, Hdd }

/// <summary>One program (all its processes together) that holds memory/CPU the game could use.</summary>
public sealed record AppHog(string ProcessName, string Friendly, double RamMb, double CpuPct, int[] Pids, bool HasWindow, bool Closable);

public sealed record DoctorFacts(double TotalRamGb, DriveKind SystemDrive, int? DiskHealth, bool? MemoryIntegrityOn, int StartupEnabled, IReadOnlyList<AppHog> Hogs);

/// <summary>
/// The "doctor": finds what is really holding a PC back (heavy background programs, an HDD system drive, too little RAM, failing disk,
/// security features that cost frames) and says it in plain words. Collection touches the system; <see cref="Evaluate"/> is pure and unit-tested.
/// </summary>
public static class PcDoctor
{
    // never offered for closing: Windows itself, drivers, security, this app and the tools a user may be working in
    private static readonly HashSet<string> Protected = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer","dwm","winlogon","csrss","svchost","services","system","lsass","wininit","smss","taskmgr","PerfLoop","MsMpEng","MpDefenderCoreService","SecurityHealthSystray",
        "SecurityHealthService","audiodg","ctfmon","sihost","fontdrvhost","RuntimeBroker","ApplicationFrameHost","SearchHost","SearchApp","StartMenuExperienceHost","ShellExperienceHost",
        "TextInputHost","LockApp","WmiPrvSE","dllhost","conhost","cmd","powershell","pwsh","WindowsTerminal","OpenConsole","claude","nvcontainer","NVDisplay.Container","RtkAudUService64",
        "RtkNGUI64","igfxCUIService","AMDRSServ","RadeonSoftware","atieclxx","atiesrxx","Memory Compression","Registry","Idle","msedgewebview2",
    };
    // tray/background apps that have no window when minimised to the tray: safe to end because they keep nothing unsaved
    private static readonly HashSet<string> TrayApps = new(StringComparer.OrdinalIgnoreCase)
    {
        "Discord","Spotify","Steam","steamwebhelper","EpicGamesLauncher","EpicWebHelper","OneDrive","Teams","ms-teams","Telegram","Slack","Zoom","Skype","Dropbox","WhatsApp","upc","EADesktop","Origin","GalaxyClient","Battle.net",
    };

    // game launchers: while a game is open it usually runs as their child or leans on them (DRM, overlay, cloud saves), so closing one can end the game
    private static readonly HashSet<string> Launchers = new(StringComparer.OrdinalIgnoreCase)
    {
        "Steam","steamwebhelper","EpicGamesLauncher","EpicWebHelper","upc","EADesktop","Origin","GalaxyClient","Battle.net",
    };

    /// <summary>Whether we may offer to close a program. Launchers are never offered while a game is open; the running game itself, Windows and security software never.</summary>
    public static bool IsClosable(string name, bool hasWindow, bool isGame, bool gameOpen) =>
        !isGame && !Protected.Contains(name) && !(gameOpen && Launchers.Contains(name)) && (hasWindow || TrayApps.Contains(name));

    public static (double totalGb, bool ok) TotalRam() { var (_, t) = SystemMetrics.Ram(); return (t / 1024.0, t > 0); }

    public static DoctorFacts Collect(string? gameProcess, IReadOnlyList<ProcInfo> cpu, DoctorFacts? previousStatic = null)
    {
        double ram = previousStatic?.TotalRamGb ?? TotalRam().totalGb;
        var drive = previousStatic?.SystemDrive ?? DriveKind.Unknown; int? health = previousStatic?.DiskHealth; bool? mi = previousStatic?.MemoryIntegrityOn;
        int startup = previousStatic?.StartupEnabled ?? 0;
        if (previousStatic is null)
        {
            (drive, health) = SystemDrive();
            mi = MemoryIntegrity();
            try { startup = Startup.StartupManager.List().Count(i => i.Enabled); } catch { }
        }
        return new DoctorFacts(ram, drive, health, mi, startup, FindHogs(gameProcess, cpu));
    }

    public static IReadOnlyList<AppHog> FindHogs(string? gameProcess, IReadOnlyList<ProcInfo> cpu)
    {
        var groups = new Dictionary<string, List<Process>>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in Process.GetProcesses())
        {
            try { if (p.Id <= 4 || p.SessionId == 0) { p.Dispose(); continue; } } catch { p.Dispose(); continue; }
            (groups.TryGetValue(p.ProcessName, out var l) ? l : groups[p.ProcessName] = new()).Add(p);
        }
        var res = new List<AppHog>();
        foreach (var (name, procs) in groups)
        {
            double ram = 0; bool win = false; string? friendly = null;
            foreach (var p in procs)
            {
                try { ram += p.WorkingSet64 / 1048576.0; if (p.MainWindowHandle != IntPtr.Zero) win = true; friendly ??= p.MainModule?.FileVersionInfo.FileDescription; } catch { }
            }
            double cp = cpu.Where(c => c.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Sum(c => c.CpuPct);
            bool isGame = gameProcess is not null && name.Equals(gameProcess, StringComparison.OrdinalIgnoreCase);
            bool closable = IsClosable(name, win, isGame, gameProcess is not null);
            if (ram >= 250 || cp >= 5) res.Add(new AppHog(name, string.IsNullOrWhiteSpace(friendly) ? name : friendly!.Trim(), ram, cp, procs.Select(p => p.Id).ToArray(), win, closable));
            foreach (var p in procs) p.Dispose();
        }
        return res.OrderByDescending(h => h.RamMb).Take(12).ToList();
    }

    /// <summary>Is Windows installed on an HDD or SSD, and what does Windows say about that disk's health (0 healthy, 1 warning, 2 unhealthy)?</summary>
    public static (DriveKind, int?) SystemDrive()
    {
        try
        {
            var letter = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\'); // "C:"
            int? diskIndex = null;
            using (var parts = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_LogicalDisk.DeviceID='{letter}'}} WHERE AssocClass=Win32_LogicalDiskToPartition"))
                foreach (ManagementObject part in parts.Get())
                    using (var drives = new ManagementObjectSearcher($"ASSOCIATORS OF {{Win32_DiskPartition.DeviceID='{part["DeviceID"]}'}} WHERE AssocClass=Win32_DiskDriveToDiskPartition"))
                        foreach (ManagementObject dd in drives.Get()) diskIndex = Convert.ToInt32(dd["Index"]);
            if (diskIndex is null) return (DriveKind.Unknown, null);
            using var pd = new ManagementObjectSearcher(new ManagementScope(@"\\.\ROOT\Microsoft\Windows\Storage"), new ObjectQuery($"SELECT MediaType, HealthStatus FROM MSFT_PhysicalDisk WHERE DeviceId='{diskIndex}'"));
            foreach (ManagementObject d in pd.Get())
            {
                var mt = Convert.ToInt32(d["MediaType"] ?? 0); var hs = d["HealthStatus"] is null ? (int?)null : Convert.ToInt32(d["HealthStatus"]);
                return (mt == 3 ? DriveKind.Hdd : mt is 4 or 5 ? DriveKind.Ssd : DriveKind.Unknown, hs);
            }
        }
        catch { }
        return (DriveKind.Unknown, null);
    }

    public static bool? MemoryIntegrity()
    {
        try { using var k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity"); return k is null ? false : (k.GetValue("Enabled") is int v && v == 1); }
        catch { return null; }
    }

    public static string Gb(double mb) => (mb / 1024.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture);

    public static IReadOnlyList<Finding> Evaluate(DoctorFacts f, double? ramUsedPct)
    {
        var o = new List<Finding>();

        var closable = f.Hogs.Where(h => h.Closable && (h.RamMb >= 300 || h.CpuPct >= 5)).Take(6).ToList();
        double freeable = closable.Sum(h => h.RamMb);
        if (closable.Count > 0 && (freeable >= 1024 || (ramUsedPct ?? 0) >= 75))
        {
            var names = string.Join(Loc.T("، "), closable.Take(4).Select(h => Loc.F("{0}: {1} جيجا", h.Friendly, Gb(h.RamMb))));
            o.Add(new("hogs", (ramUsedPct ?? 0) >= 75 ? Severity.Warning : Severity.Info,
                Loc.F("برامج مفتوحة تاكل {0} جيجا من ذاكرتك", Gb(freeable)),
                Loc.F("{0}. كل ما تقفل برامج غير لعبتك، تزيد الذاكرة والمعالج المتاحين لها فتقل التقطيعات.", names),
                Array.Empty<string>(), "close.hogs", Loc.F("أغلقها وحرّر {0} جيجا", Gb(freeable))));
        }

        if (f.SystemDrive == DriveKind.Hdd)
            o.Add(new("disk.hdd", Severity.Warning, Loc.T("ويندوز مثبّت على قرص بطيء (هارد HDD)"),
                Loc.T("هذا أكبر سبب لبطء الجهاز وطول تحميل الألعاب، وما في إعداد يعوّضه. الحل الحقيقي قرص SSD رخيص تنقل عليه ويندوز وألعابك."), Array.Empty<string>()));
        if (f.DiskHealth is 1 or 2)
            o.Add(new("disk.health", f.DiskHealth == 2 ? Severity.Critical : Severity.Warning, Loc.T("قرصك يعطي تحذير صحة"),
                Loc.T("ويندوز يقول إن القرص فيه مشكلة. انسخ ملفاتك المهمة الآن واستشر فنّي قبل ما يتعطل."), Array.Empty<string>()));

        if (f.TotalRamGb > 0 && f.TotalRamGb < 7.5)
            o.Add(new("ram.small", Severity.Warning, Loc.F("ذاكرتك {0:F0} جيجا فقط", f.TotalRamGb), Loc.T("الألعاب الحديثة تتعب مع هذا الحجم وتتقطع. زيادة الرام إلى 16 جيجا أوضح حل. وفي الأثناء أغلق كل برنامج غير اللعبة."), Array.Empty<string>()));
        else if (f.TotalRamGb > 0 && f.TotalRamGb < 15.5)
            o.Add(new("ram.low", Severity.Info, Loc.F("ذاكرتك {0:F0} جيجا", f.TotalRamGb), Loc.T("16 جيجا هو الحجم الكافي لأغلب الألعاب الحديثة. إن لاحظت تقطيعاً، أغلق المتصفح والبرامج قبل اللعب."), Array.Empty<string>()));

        if (f.MemoryIntegrityOn == true)
            o.Add(new("security.vbs", Severity.Info, Loc.T("ميزة أمان في ويندوز تأخذ من فريماتك أحياناً"),
                Loc.T("«سلامة الذاكرة» (Memory Integrity) شغّالة. اختبارات Tom's Hardware وجدت أنها تكلّف من 0% إلى 10% من الفريمات حسب اللعبة. نتركها لك لأنها تحميك من البرامج الخبيثة — لو تبي تطفيها: أمان ويندوز ← أمان الجهاز ← عزل النواة."), Array.Empty<string>()));

        if (f.StartupEnabled >= 8)
            o.Add(new("startup.many", Severity.Info, Loc.F("{0} برنامج يشتغل مع بداية ويندوز", f.StartupEnabled), Loc.T("كل واحد ياخذ جزء من الذاكرة والمعالج طوال الوقت وقبل ما تلعب. راجعها من «أدوات» وأطفئ اللي ما تحتاجه."), Array.Empty<string>(), "nav.tools", Loc.T("راجعها")));
        return o;
    }

    public sealed record CloseResult(int Closed, IReadOnlyList<string> StillOpen);

    /// <summary>Asks windowed apps to close politely (they may ask to save); tray apps without a window are ended. Never force-kills a window with unsaved work.</summary>
    public static async Task<CloseResult> CloseAsync(IEnumerable<AppHog> apps)
    {
        var left = new List<string>(); int closed = 0;
        foreach (var a in apps.Where(a => a.Closable))
        {
            foreach (var pid in a.Pids)
                // only the process itself, never its children: a game started from a launcher is the launcher's child, and a tree kill would end it too
                // (every same-named helper process is already in a.Pids)
                try { using var p = Process.GetProcessById(pid); if (TrayApps.Contains(a.ProcessName)) p.Kill(); else if (p.MainWindowHandle != IntPtr.Zero) p.CloseMainWindow(); } catch { }
        }
        await Task.Delay(3500);
        foreach (var a in apps.Where(a => a.Closable))
        {
            bool alive = false;
            foreach (var pid in a.Pids) try { using var p = Process.GetProcessById(pid); if (!p.HasExited) alive = true; } catch { }
            if (alive) left.Add(a.Friendly); else closed++;
        }
        return new CloseResult(closed, left);
    }
}
