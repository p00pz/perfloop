using System.Runtime.InteropServices;

namespace PerfLoop.Core.Tweaks;

public static class SystemFacts
{
    [StructLayout(LayoutKind.Sequential)]
    private struct SYSTEM_POWER_STATUS { public byte ACLineStatus, BatteryFlag, BatteryLifePercent, SystemStatusFlag; public int BatteryLifeTime, BatteryFullLifeTime; }
    [DllImport("kernel32.dll")] private static extern bool GetSystemPowerStatus(out SYSTEM_POWER_STATUS s);

    private static readonly Lazy<bool> _laptop = new(() => GetSystemPowerStatus(out var s) && s.BatteryFlag != 128 && s.BatteryFlag != 255);
    /// <summary>True when Windows reports a system battery (BatteryFlag 128 = none). Power tweaks are hidden there.</summary>
    public static bool IsLaptop => _laptop.Value;
    /// <summary>On a battery-powered machine currently unplugged (AC line status 0).</summary>
    public static bool OnBattery => GetSystemPowerStatus(out var s) && s.ACLineStatus == 0 && s.BatteryFlag != 128 && s.BatteryFlag != 255;

    [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint param, int[] vparam, uint winIni);

    /// <summary>HKCU mouse values are only read at logon; this pushes them to the live session (SPI_SETMOUSE).</summary>
    public static void ApplyMouseSettingsNow()
    {
        using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Control Panel\Mouse");
        int Get(string n) => int.TryParse(k?.GetValue(n)?.ToString(), out var v) ? v : 0;
        SystemParametersInfo(0x0004, 0, new[] { Get("MouseThreshold1"), Get("MouseThreshold2"), Get("MouseSpeed") }, 0x01 | 0x02);
    }
}
