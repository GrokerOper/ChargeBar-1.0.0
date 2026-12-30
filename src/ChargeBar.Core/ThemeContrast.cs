namespace ChargeBar.Core;

public readonly record struct Rgba(byte A, byte R, byte G, byte B);

public static class ThemeContrast
{
    public static bool TryParse(string? hex, out Rgba color)
    {
        color = default;
        if (string.IsNullOrWhiteSpace(hex))
            return false;

        var value = hex.Trim();
        if (value.StartsWith('#'))
            value = value[1..];

        try
        {
            if (value.Length == 3)
            {
                color = new Rgba(
                    255,
                    Convert.ToByte(new string(value[0], 2), 16),
                    Convert.ToByte(new string(value[1], 2), 16),
                    Convert.ToByte(new string(value[2], 2), 16));
                return true;
            }

            if (value.Length == 6)
            {
                color = new Rgba(
                    255,
                    Convert.ToByte(value[..2], 16),
                    Convert.ToByte(value[2..4], 16),
                    Convert.ToByte(value[4..6], 16));
                return true;
            }

            if (value.Length == 8)
            {
                color = new Rgba(
                    Convert.ToByte(value[..2], 16),
                    Convert.ToByte(value[2..4], 16),
                    Convert.ToByte(value[4..6], 16),
                    Convert.ToByte(value[6..8], 16));
                return true;
            }
        }
        catch (FormatException)
        {
            return false;
        }
        catch (OverflowException)
        {
            return false;
        }

        return false;
    }

    public static Rgba Parse(string? hex, Rgba fallback) =>
        TryParse(hex, out var color) ? color : fallback;

    public static Rgba Composite(Rgba foreground, Rgba background)
    {
        var t = foreground.A / 255.0;
        return new Rgba(
            255,
            Mix(foreground.R, background.R, t),
            Mix(foreground.G, background.G, t),
            Mix(foreground.B, background.B, t));
    }

    public static Rgba EffectiveBackground(string? themeBackground, string surface = ThemePresets.DarkTaskbar)
    {
        var bg = Parse(themeBackground, new Rgba(230, 18, 20, 24));
        var under = Parse(surface, new Rgba(255, 28, 28, 28));
        return Composite(bg, under);
    }

    public static double ContrastRatio(Rgba first, Rgba second)
    {
        var l1 = RelativeLuminance(first);
        var l2 = RelativeLuminance(second);
        var lighter = Math.Max(l1, l2);
        var darker = Math.Min(l1, l2);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static double ContrastOnBackground(string? color, Rgba background)
    {
        var parsed = Parse(color, new Rgba(255, 244, 246, 248));
        return ContrastRatio(Composite(parsed, background), background);
    }

    public static double ColorDistance(string? first, string? second)
    {
        var a = Parse(first, default);
        var b = Parse(second, default);
        var dr = a.R - b.R;
        var dg = a.G - b.G;
        var db = a.B - b.B;
        return Math.Sqrt(dr * dr + dg * dg + db * db);
    }

    public static bool IsLight(Rgba color) => RelativeLuminance(color) >= 0.45;

    public static Rgba Opaque(Rgba color) => color with { A = 255 };

    public static Rgba MixToward(Rgba color, Rgba toward, double amount)
    {
        amount = Math.Clamp(amount, 0, 1);
        return new Rgba(
            255,
            Mix(toward.R, color.R, amount),
            Mix(toward.G, color.G, amount),
            Mix(toward.B, color.B, amount));
    }

    public static string ToHex(Rgba color) =>
        $"#{color.A:X2}{color.R:X2}{color.G:X2}{color.B:X2}";

    private static double RelativeLuminance(Rgba color) =>
        0.2126 * Linear(color.R) + 0.7152 * Linear(color.G) + 0.0722 * Linear(color.B);

    private static double Linear(byte channel)
    {
        var c = channel / 255.0;
        return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
    }

    private static byte Mix(byte foreground, byte background, double amount) =>
        (byte)Math.Clamp((int)Math.Round(foreground * amount + background * (1 - amount)), 0, 255);
}
