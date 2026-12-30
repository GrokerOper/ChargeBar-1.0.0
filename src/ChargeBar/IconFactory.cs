using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ChargeBar.Core;
using Path = Avalonia.Controls.Shapes.Path;

namespace ChargeBar;

internal static class IconFactory
{
    public static Control Create(KnownDevice device, IBrush brush, double size)
    {
        if (!string.IsNullOrWhiteSpace(device.CustomIconPath) && File.Exists(device.CustomIconPath))
        {
            try
            {
                return new Image
                {
                    Source = new Bitmap(device.CustomIconPath),
                    Width = size,
                    Height = size,
                    Stretch = Stretch.Uniform
                };
            }
            catch
            {
                // fall back to built-in glyph
            }
        }

        var icon = device.Icon == "auto" ? DeviceKindClassifier.DefaultIcon(device.Kind) : device.Icon;
        return new Viewbox
        {
            Width = size,
            Height = size,
            Child = new Path
            {
                Data = Geometry.Parse(Glyph(icon)),
                Fill = brush,
                Stretch = Stretch.Uniform
            }
        };
    }

    public static string Glyph(string icon) => icon switch
    {
        "headset" => "M12 3a8 8 0 0 0-8 8v5a3 3 0 0 0 3 3h1v-7H6a6 6 0 0 1 12 0h-2v7h1a3 3 0 0 0 3-3v-5a8 8 0 0 0-8-8z",
        "keyboard" => "M3 6h18a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H3a1 1 0 0 1-1-1V7a1 1 0 0 1 1-1zm2 3v2h2V9H5zm4 0v2h2V9H9zm4 0v2h2V9h-2zm4 0v2h2V9h-2zM5 13v2h10v-2H5zm12 0v2h2v-2h-2z",
        "mouse" => "M12 3a6 6 0 0 0-6 6v6a6 6 0 0 0 12 0V9a6 6 0 0 0-6-6zm-1 3h2v4h-2V6z",
        "gamepad" => "M7 8h10a4 4 0 0 1 4 4v1a4 4 0 0 1-7.5 1.9L12 14l-1.5.9A4 4 0 0 1 3 13v-1a4 4 0 0 1 4-4zm0 3v1H6v1h1v1h1v-1h1v-1H8v-1H7zm9.5.5a1 1 0 1 0 0 2 1 1 0 0 0 0-2zm-2 2a1 1 0 1 0 0 2 1 1 0 0 0 0-2z",
        _ => "M7 7h10v10H7z"
    };
}

internal static class TrayIconFactory
{
    public static WindowIcon Create()
    {
        const int size = 32;
        var pixels = new byte[size * size * 4];
        for (var y = 0; y < size; y++)
        {
            for (var x = 0; x < size; x++)
            {
                var i = (y * size + x) * 4;
                var body = x is >= 6 and <= 23 && y is >= 10 and <= 22;
                var tip = x is >= 24 and <= 27 && y is >= 14 and <= 18;
                var hollow = body && x is >= 8 and <= 21 && y is >= 12 and <= 20 && x > 17;
                byte r = 18, g = 20, b = 24, a = 255;
                if ((body || tip) && !hollow)
                {
                    r = 124; g = 219; b = 176;
                }
                else if (hollow)
                {
                    r = 28; g = 36; b = 40;
                }

                pixels[i] = b;
                pixels[i + 1] = g;
                pixels[i + 2] = r;
                pixels[i + 3] = a;
            }
        }

        var bitmap = new WriteableBitmap(new PixelSize(size, size), new Vector(96, 96), Avalonia.Platform.PixelFormat.Bgra8888, Avalonia.Platform.AlphaFormat.Premul);
        using (var frame = bitmap.Lock())
            System.Runtime.InteropServices.Marshal.Copy(pixels, 0, frame.Address, pixels.Length);

        using var stream = new MemoryStream();
        bitmap.Save(stream);
        stream.Position = 0;
        return new WindowIcon(stream);
    }
}

internal static class ColorUtil
{
    public static Color Parse(string? hex, Color fallback)
    {
        if (string.IsNullOrWhiteSpace(hex))
            return fallback;
        try { return Color.Parse(hex); }
        catch { return fallback; }
    }

    public static IBrush Brush(string? hex, string fallback) =>
        new SolidColorBrush(Parse(hex, Color.Parse(fallback)));
}
