using System.Runtime.InteropServices;
using Avalonia;

namespace ChargeBar;

internal static class ScreenMetrics
{
    public static PixelRect Primary()
    {
        if (!OperatingSystem.IsWindows() && TryX11(out var rect))
            return rect;
        return new PixelRect(0, 0, 1280, 720);
    }

    private static bool TryX11(out PixelRect rect)
    {
        rect = default;
        try
        {
            var display = XOpenDisplay(IntPtr.Zero);
            if (display == IntPtr.Zero)
                return false;
            var screen = XDefaultScreen(display);
            var width = XDisplayWidth(display, screen);
            var height = XDisplayHeight(display, screen);
            XCloseDisplay(display);
            if (width <= 0 || height <= 0)
                return false;
            rect = new PixelRect(0, 0, width, height);
            return true;
        }
        catch
        {
            return false;
        }
    }

    [DllImport("libX11.so.6")]
    private static extern IntPtr XOpenDisplay(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XDefaultScreen(IntPtr display);

    [DllImport("libX11.so.6")]
    private static extern int XDisplayWidth(IntPtr display, int screen);

    [DllImport("libX11.so.6")]
    private static extern int XDisplayHeight(IntPtr display, int screen);

    [DllImport("libX11.so.6")]
    private static extern int XCloseDisplay(IntPtr display);
}
