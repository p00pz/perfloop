using Microsoft.Win32;
using PerfLoop.Core;

namespace PerfLoop.Core.Startup;

public sealed record StartupItem(string Name, string Command, string Scope, bool Enabled)
{
    public string Exe => ExtractExe(Command);
    public static string ExtractExe(string cmd)
    {
        cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
        if (cmd.StartsWith('"')) { var e = cmd.IndexOf('"', 1); return e > 0 ? cmd[1..e] : cmd.Trim('"'); }
        var i = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); return i > 0 ? cmd[..(i + 4)] : cmd;
    }
}

/// <summary>
/// Lists and toggles Run-key startup apps the same way Task Manager does: the entry itself is never deleted,
/// only the StartupApproved flag flips (02 = enabled, 03 = disabled), so enabling again restores it exactly.
/// </summary>
public static class StartupManager
{
    private const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Approved = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private static readonly string[] Protected = { "SecurityHealth", "Windows Defender", "WindowsDefender", "OneDrive" /* kept visible, but see IsCritical */ };

    public static bool IsCritical(StartupItem i) => i.Name.Contains("SecurityHealth", StringComparison.OrdinalIgnoreCase) || i.Name.Contains("Defender", StringComparison.OrdinalIgnoreCase)
        || i.Command.Contains("\\Windows Defender\\", StringComparison.OrdinalIgnoreCase) || i.Name.Contains("Audio", StringComparison.OrdinalIgnoreCase) || i.Name.Contains("Realtek", StringComparison.OrdinalIgnoreCase);

    public static List<StartupItem> List()
    {
        var o = new List<StartupItem>();
        foreach (var (hive, scope) in new[] { (Registry.CurrentUser, Loc.T("المستخدم")), (Registry.LocalMachine, Loc.T("كل المستخدمين")) })
        {
            using var run = hive.OpenSubKey(Run); if (run is null) continue;
            using var ap = hive.OpenSubKey(Approved);
            foreach (var n in run.GetValueNames())
            {
                if (run.GetValue(n) is not string cmd || string.IsNullOrWhiteSpace(n)) continue;
                o.Add(new StartupItem(n, cmd, scope, IsEnabled(ap?.GetValue(n) as byte[])));
            }
        }
        return o.OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static bool IsEnabled(byte[]? flag) => flag is null || flag.Length == 0 || (flag[0] & 1) == 0; // even first byte (02/06) = enabled, odd (03/07) = disabled

    public static byte[] FlagBytes(bool enabled)
    {
        var b = new byte[12]; b[0] = enabled ? (byte)2 : (byte)3;
        if (!enabled) BitConverter.GetBytes(DateTime.UtcNow.ToFileTimeUtc()).CopyTo(b, 4);
        return b;
    }

    public static void SetEnabled(StartupItem item, bool enabled)
    {
        var hive = item.Scope == Loc.T("المستخدم") ? Registry.CurrentUser : Registry.LocalMachine;
        using var k = hive.CreateSubKey(Approved, true);
        k.SetValue(item.Name, FlagBytes(enabled), RegistryValueKind.Binary);
    }
}
