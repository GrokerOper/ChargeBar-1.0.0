using System.Runtime.Versioning;
using System.Text;
using ChargeBar.Core;

namespace ChargeBar.Windows;

internal static class FullscreenProbe
{
    public static bool ForegroundCoversItsMonitor(out bool foregroundIsChargeBar)
    {
        foregroundIsChargeBar = false;
        if (!OperatingSystem.IsWindows())
            return false;
        return ForegroundCoversItsMonitorWindows(out foregroundIsChargeBar);
    }

    [SupportedOSPlatform("windows")]
    private static bool ForegroundCoversItsMonitorWindows(out bool foregroundIsChargeBar)
    {
        foregroundIsChargeBar = false;
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero)
            return false;

        NativeMethods.GetWindowThreadProcessId(hwnd, out var processId);
        foregroundIsChargeBar = processId == (uint)Environment.ProcessId;
        if (foregroundIsChargeBar)
            return false;

        if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd))
            return false;

        var className = new StringBuilder(256);
        if (NativeMethods.GetClassName(hwnd, className, className.Capacity) > 0
            && OverlayLayout.IsDesktopShellClass(className.ToString()))
            return false;

        if (!NativeMethods.GetWindowRect(hwnd, out var rect))
            return false;

        var monitor = NativeMethods.MonitorFromWindow(hwnd, NativeMethods.MONITOR_DEFAULTTONEAREST);
        if (monitor == IntPtr.Zero)
            return false;

        var info = new NativeMethods.MONITORINFO { cbSize = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MONITORINFO>() };
        if (!NativeMethods.GetMonitorInfo(monitor, ref info))
            return false;

        var window = new ScreenRect(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top);
        var screen = new ScreenRect(
            info.rcMonitor.Left,
            info.rcMonitor.Top,
            info.rcMonitor.Right - info.rcMonitor.Left,
            info.rcMonitor.Bottom - info.rcMonitor.Top);
        return OverlayLayout.WindowCoversMonitor(window, screen);
    }
}
