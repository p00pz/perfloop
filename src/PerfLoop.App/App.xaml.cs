using System.IO;
using System.Windows;
using PerfLoop.Core;

namespace PerfLoop.App;

public partial class App : Application
{
    private static readonly string LogPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PerfLoop", "perfloop.log");

    public static void Log(string what, Exception? ex = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(LogPath, $"[{DateTime.Now:s}] {what} {ex}{Environment.NewLine}");
        }
        catch { /* logging must never throw */ }
    }

    private static System.Threading.Mutex? _single;
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr h, int cmd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr h);

    /// <summary>Relaunch ourselves (used after the language changes); the new copy waits for this one to exit before taking the single-instance lock.</summary>
    public static void Restart()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (exe is not null) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(exe, $"--wait-parent {Environment.ProcessId}") { UseShellExecute = true });
        }
        catch (Exception ex) { Log("restart failed", ex); return; }
        Current.Shutdown();
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        // language: developer override first (--lang ar|en), otherwise the saved choice / Windows language (decided inside Loc)
        var li = Array.IndexOf(e.Args, "--lang");
        if (li >= 0 && li + 1 < e.Args.Length) Loc.Lang = e.Args[li + 1];
        var wi = Array.IndexOf(e.Args, "--wait-parent");
        if (wi >= 0 && wi + 1 < e.Args.Length && int.TryParse(e.Args[wi + 1], out var ppid))
        {
            try { System.Diagnostics.Process.GetProcessById(ppid).WaitForExit(8000); } catch { /* already gone */ }
        }
        var di = Array.IndexOf(e.Args, "--dir");
        if (di >= 0 && di + 1 < e.Args.Length) Loc.LayoutRtl = e.Args[di + 1] == "rtl";
        Services.LocUi.Install();
        // Headless mode used by the uninstaller: put every journaled setting back, then exit without showing a window.
        if (e.Args.Contains("--revert-all"))
        {
            try { new PerfLoop.Core.Tweaks.TweakEngine().RevertAll(); Log("revert-all: done"); Shutdown(0); }
            catch (Exception ex) { Log("revert-all failed", ex); Shutdown(1); }
            return;
        }
        // Only one copy at a time: a second double-click just brings the running window to the front (headless/snapshot runs are exempt).
        if (!e.Args.Contains("--snap"))
        {
            _single = new System.Threading.Mutex(true, "PerfLoop-7C0E2B3A-single", out bool first);
            if (!first)
            {
                try
                {
                    foreach (var p in System.Diagnostics.Process.GetProcessesByName("PerfLoop"))
                        if (p.Id != Environment.ProcessId && p.MainWindowHandle != IntPtr.Zero) { ShowWindow(p.MainWindowHandle, 9); SetForegroundWindow(p.MainWindowHandle); }
                }
                catch { }
                Shutdown(0); return;
            }
        }
        DispatcherUnhandledException += (_, a) =>
        {
            Log("UI exception", a.Exception); a.Handled = true;
            Services.Svc.Ui?.Toast(Loc.T("حصل خطأ غير متوقع — سُجّل في perfloop.log"), false);
        };
        AppDomain.CurrentDomain.UnhandledException += (_, a) => Log("Fatal", a.ExceptionObject as Exception);
        TaskScheduler.UnobservedTaskException += (_, a) => { Log("Task exception", a.Exception); a.SetObserved(); };
        base.OnStartup(e);
    }
}
