namespace ChargeBar.Core;

public readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;
}

public static class TaskbarPlacement
{
    public static ScreenRect PlaceAfterWeather(
        ScreenRect taskbar,
        int overlayWidth,
        int overlayHeight,
        int weatherReservePx,
        int offsetX,
        int offsetY)
    {
        var x = taskbar.X + Math.Max(0, weatherReservePx) + offsetX;
        var y = taskbar.Y + Math.Max(0, (taskbar.Height - overlayHeight) / 2) + offsetY;

        if (taskbar.Width >= taskbar.Height)
        {
            var maxX = taskbar.Right - overlayWidth - 4;
            if (x > maxX)
                x = Math.Max(taskbar.X + 4, maxX);
            if (y < taskbar.Y)
                y = taskbar.Y;
            if (y + overlayHeight > taskbar.Bottom)
                y = taskbar.Bottom - overlayHeight;
        }
        else
        {
            x = taskbar.X + Math.Max(0, (taskbar.Width - overlayWidth) / 2) + offsetX;
            y = taskbar.Y + Math.Max(0, weatherReservePx) + offsetY;
        }

        return new ScreenRect(x, y, overlayWidth, overlayHeight);
    }
}
