using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace ImageProjector.Wpf;

/// <summary>A connected screen, in physical pixels.</summary>
public sealed record MonitorInfo(string Device, int Number, bool IsPrimary, Int32Rect Bounds)
{
    public string Label => $"Screen {Number}{(IsPrimary ? " (main)" : "")} · {Bounds.Width} × {Bounds.Height}";
    public override string ToString() => Label;
}

/// <summary>Lists screens and places windows on them, without pulling in Windows Forms.</summary>
internal static class Monitors
{
    public static List<MonitorInfo> All()
    {
        var result = new List<MonitorInfo>();
        EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (handle, _, _, _) =>
        {
            var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
            if (GetMonitorInfo(handle, ref info))
            {
                var r = info.rcMonitor;
                result.Add(new MonitorInfo(info.szDevice, 0, (info.dwFlags & 1) != 0,
                    new Int32Rect(r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top)));
            }
            return true;
        }, IntPtr.Zero);

        // Number them like Windows Settings does, from the device name (\\.\DISPLAY2 is screen 2).
        return result
            .Select((m, i) => m with { Number = ParseNumber(m.Device) ?? i + 1 })
            .OrderBy(m => m.Number)
            .ToList();
    }

    /// <summary>The device name of the screen most of the window is on.</summary>
    public static string? DeviceOf(Window window)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        if (hwnd == IntPtr.Zero) return null;
        var monitor = MonitorFromWindow(hwnd, 2 /* MONITOR_DEFAULTTONEAREST */);
        var info = new MONITORINFOEX { cbSize = Marshal.SizeOf<MONITORINFOEX>() };
        return GetMonitorInfo(monitor, ref info) ? info.szDevice : null;
    }

    /// <summary>Moves a window onto the screen, covering it. Call once the window has a handle.</summary>
    public static void Cover(Window window, MonitorInfo monitor)
    {
        var hwnd = new WindowInteropHelper(window).Handle;
        var b = monitor.Bounds;
        SetWindowPos(hwnd, IntPtr.Zero, b.X, b.Y, b.Width, b.Height, 0x0004 /* SWP_NOZORDER */ | 0x0010 /* SWP_NOACTIVATE */);
    }

    private static int? ParseNumber(string device)
    {
        var digits = new string(device.Reverse().TakeWhile(char.IsDigit).Reverse().ToArray());
        return int.TryParse(digits, out var n) ? n : null;
    }

    private delegate bool MonitorEnumProc(IntPtr monitor, IntPtr hdc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MONITORINFOEX
    {
        public int cbSize;
        public RECT rcMonitor;
        public RECT rcWork;
        public uint dwFlags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string szDevice;
    }

    [DllImport("user32.dll")]
    private static extern bool EnumDisplayMonitors(IntPtr hdc, IntPtr clip, MonitorEnumProc callback, IntPtr data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MONITORINFOEX info);

    [DllImport("user32.dll")]
    private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
