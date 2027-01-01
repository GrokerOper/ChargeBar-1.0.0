namespace ChargeBar.Core;

public static class OverlayLayout
{
    public static ScreenRect Place(
        AppSettings settings,
        ScreenRect taskbar,
        int overlayWidth,
        int overlayHeight,
        IReadOnlyList<ScreenRect> screens)
    {
        if (settings.UseCustomPosition)
        {
            return ClampToVisible(
                settings.CustomX,
                settings.CustomY,
                overlayWidth,
                overlayHeight,
                screens);
        }

        return TaskbarPlacement.PlaceAfterWeather(
            taskbar,
            overlayWidth,
            overlayHeight,
            settings.WeatherReservePx,
            settings.OffsetX,
            settings.OffsetY);
    }

    public static ScreenRect ClampToVisible(
        int x,
        int y,
        int width,
        int height,
        IReadOnlyList<ScreenRect> screens)
    {
        width = Math.Max(1, width);
        height = Math.Max(1, height);
        if (screens is null || screens.Count == 0)
            return new ScreenRect(x, y, width, height);

        var overlay = new ScreenRect(x, y, width, height);
        var target = screens[0];
        var bestOverlap = -1;
        foreach (var screen in screens)
        {
            var overlap = OverlapArea(overlay, screen);
            if (overlap > bestOverlap)
            {
                bestOverlap = overlap;
                target = screen;
            }
        }

        if (bestOverlap <= 0)
            target = Nearest(screens, x + width / 2, y + height / 2);

        var maxX = target.Right - width;
        var maxY = target.Bottom - height;
        var clampedX = width >= target.Width ? target.X : Math.Clamp(x, target.X, Math.Max(target.X, maxX));
        var clampedY = height >= target.Height ? target.Y : Math.Clamp(y, target.Y, Math.Max(target.Y, maxY));
        return new ScreenRect(clampedX, clampedY, width, height);
    }

    public static void ResetToTaskbar(AppSettings settings)
    {
        settings.UseCustomPosition = false;
        settings.LockPosition = true;
    }

    public static void RememberCustomPosition(AppSettings settings, int x, int y)
    {
        settings.UseCustomPosition = true;
        settings.LockPosition = false;
        settings.CustomX = x;
        settings.CustomY = y;
    }

    public static bool IsDesktopShellClass(string? className)
    {
        if (string.IsNullOrWhiteSpace(className))
            return false;
        return className.Equals("Progman", StringComparison.OrdinalIgnoreCase)
               || className.Equals("WorkerW", StringComparison.OrdinalIgnoreCase)
               || className.Equals("Shell_TrayWnd", StringComparison.OrdinalIgnoreCase)
               || className.Equals("Shell_SecondaryTrayWnd", StringComparison.OrdinalIgnoreCase);
    }

    public static bool WindowCoversMonitor(ScreenRect window, ScreenRect monitor, int slop = 2)
    {
        if (monitor.Width <= 0 || monitor.Height <= 0)
            return false;
        return window.X <= monitor.X + slop
               && window.Y <= monitor.Y + slop
               && window.Right >= monitor.Right - slop
               && window.Bottom >= monitor.Bottom - slop;
    }

    public static bool ShouldHideForFullscreen(
        bool stayOnTop,
        bool userHidden,
        bool foregroundIsChargeBar,
        bool foregroundCoversMonitor)
    {
        if (userHidden)
            return true;
        if (stayOnTop)
            return false;
        if (foregroundIsChargeBar)
            return false;
        return foregroundCoversMonitor;
    }

    private static int OverlapArea(ScreenRect a, ScreenRect b)
    {
        var left = Math.Max(a.X, b.X);
        var top = Math.Max(a.Y, b.Y);
        var right = Math.Min(a.Right, b.Right);
        var bottom = Math.Min(a.Bottom, b.Bottom);
        var w = right - left;
        var h = bottom - top;
        if (w <= 0 || h <= 0)
            return 0;
        return w * h;
    }

    private static ScreenRect Nearest(IReadOnlyList<ScreenRect> screens, int x, int y)
    {
        var best = screens[0];
        var bestDist = long.MaxValue;
        foreach (var screen in screens)
        {
            var cx = screen.X + screen.Width / 2;
            var cy = screen.Y + screen.Height / 2;
            var dx = (long)cx - x;
            var dy = (long)cy - y;
            var dist = dx * dx + dy * dy;
            if (dist < bestDist)
            {
                bestDist = dist;
                best = screen;
            }
        }

        return best;
    }
}
