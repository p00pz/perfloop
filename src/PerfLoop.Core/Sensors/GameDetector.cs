using System.Diagnostics;

namespace PerfLoop.Core.Sensors;

public sealed record GameCandidate(string ProcessName, string ExeName, string Title, int Pid, double WorkingSetMb, bool LikelyGame, string? Path = null);

/// <summary>Finds windowed processes that render with D3D/Vulkan and are not browsers/system apps, so the user never types a process name.</summary>
public static class GameDetector
{
    private static readonly HashSet<string> Ignore = new(StringComparer.OrdinalIgnoreCase)
    { "explorer", "dwm", "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "msedgewebview2", "discord", "spotify", "steamwebhelper",
      "searchhost", "startmenuexperiencehost", "textinputhost", "applicationframehost", "systemsettings", "shellexperiencehost",
      "epicgameslauncher", "epicwebhelper", "rainmeter", "steam", "galaxyclient", "eadesktop", "ealauncher", "origin", "ubisoftconnect", "upc", "battle.net", "battlenet", "gamebar", "gamebarftserver", "xboxpcapp", "nvidia share", "nvcontainer", "nvidia overlay", "radeonsoftware", "amdrsserv", "msiafterburner", "rtss", "hwinfo64", "capframex", "lghub", "razer synapse 3", "wallpaper32", "wallpaper64", "whatsapp", "telegram", "notepad", "mspaint", "winword", "excel", "powerpnt", "vlc", "mpc-hc64", "potplayermini64",
      "svchost", "runtimebroker", "sihost", "ctfmon", "dllhost", "backgroundtaskhost", "smartscreen", "securityhealthsystray", "widgets", "lockapp", "searchapp", "searchui", "systemsettingsbroker", "wwahost", "gamingservices", "claude", "code", "devenv", "powershell", "pwsh", "windowsterminal", "cmd", "conhost", "perfloop", "taskmgr", "obs64", "slack", "teams" };
    private static readonly string[] GpuModules = { "d3d12.dll", "d3d11.dll", "vulkan-1.dll", "opengl32.dll" };

    public static IReadOnlyList<GameCandidate> Find()
    {
        var res = new List<GameCandidate>();
        foreach (var p in Process.GetProcesses())
        {
            try
            {
                // a real game has a visible window with a title; hidden message-only windows (svchost and friends) are not games
                if (p.MainWindowHandle == IntPtr.Zero || string.IsNullOrWhiteSpace(p.MainWindowTitle) || Ignore.Contains(p.ProcessName) || p.Id == Environment.ProcessId) continue;
                bool gpu = false;
                try { gpu = p.Modules.Cast<ProcessModule>().Any(m => GpuModules.Contains(m.ModuleName, StringComparer.OrdinalIgnoreCase)); } catch { /* protected / anti-cheat */ }
                string? path = null; try { path = p.MainModule?.FileName; } catch { }
                if (path is not null && path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)) continue;   // anything shipped inside C:\Windows is not a game
                res.Add(new GameCandidate(p.ProcessName, p.ProcessName + ".exe", p.MainWindowTitle, p.Id, p.WorkingSet64 / 1048576.0, gpu, path));
            }
            catch { }
            finally { p.Dispose(); }
        }
        return res.OrderByDescending(r => r.LikelyGame).ThenByDescending(r => r.WorkingSetMb).ToList();
    }
}
