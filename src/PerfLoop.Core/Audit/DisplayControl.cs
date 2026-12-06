using System.Runtime.InteropServices;

namespace PerfLoop.Core.Audit;

public sealed record DisplayState(int Width, int Height, int Bpp, int CurrentHz, int MaxHz);

/// <summary>Primary display refresh rate: read, and change with Windows' own test-then-apply API.</summary>
public static class DisplayControl
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmDeviceName;
        public short dmSpecVersion, dmDriverVersion, dmSize, dmDriverExtra;
        public int dmFields;
        public int dmPositionX, dmPositionY, dmDisplayOrientation, dmDisplayFixedOutput;
        public short dmColor, dmDuplex, dmYResolution, dmTTOption, dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel, dmPelsWidth, dmPelsHeight, dmDisplayFlags, dmDisplayFrequency, dmICMMethod, dmICMIntent, dmMediaType, dmDitherType, dmReserved1, dmReserved2, dmPanningWidth, dmPanningHeight;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettingsW(string? dev, int mode, ref DEVMODE dm);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int ChangeDisplaySettingsExW(string? dev, ref DEVMODE dm, IntPtr hwnd, uint flags, IntPtr lp);

    private const int ENUM_CURRENT = -1, DM_DISPLAYFREQUENCY = 0x400000, CDS_UPDATEREGISTRY = 1, CDS_TEST = 2, DISP_CHANGE_SUCCESSFUL = 0;

    private static DEVMODE New() => new() { dmSize = (short)Marshal.SizeOf<DEVMODE>() };

    public static DisplayState? Read()
    {
        var cur = New();
        if (!EnumDisplaySettingsW(null, ENUM_CURRENT, ref cur)) return null;
        int max = cur.dmDisplayFrequency;
        for (int i = 0; ; i++)
        {
            var m = New(); if (!EnumDisplaySettingsW(null, i, ref m)) break;
            if (m.dmPelsWidth == cur.dmPelsWidth && m.dmPelsHeight == cur.dmPelsHeight && m.dmBitsPerPel == cur.dmBitsPerPel && m.dmDisplayFrequency > max) max = m.dmDisplayFrequency;
        }
        return new DisplayState(cur.dmPelsWidth, cur.dmPelsHeight, cur.dmBitsPerPel, cur.dmDisplayFrequency, max);
    }

    /// <summary>Validates the mode with CDS_TEST first so an unsupported rate never touches the screen.</summary>
    public static bool TrySetRefresh(int hz)
    {
        var dm = New(); if (!EnumDisplaySettingsW(null, ENUM_CURRENT, ref dm)) return false;
        dm.dmDisplayFrequency = hz; dm.dmFields = DM_DISPLAYFREQUENCY;
        if (ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, CDS_TEST, IntPtr.Zero) != DISP_CHANGE_SUCCESSFUL) return false;
        return ChangeDisplaySettingsExW(null, ref dm, IntPtr.Zero, CDS_UPDATEREGISTRY, IntPtr.Zero) == DISP_CHANGE_SUCCESSFUL;
    }
}
