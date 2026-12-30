namespace ChargeBar.Core;

public sealed record ThemeChoice(string Key, string Label)
{
    public override string ToString() => Label;
}

public static class ThemePresets
{
    public const string CustomKey = "custom";
    public const string DarkTaskbar = "#FF1C1C1C";

    public static IReadOnlyList<string> Keys { get; } =
    [
        "graphite", "light", "glass", "razer", "minimal",
        "midnight", "paper", "ember", "ocean", "contrast"
    ];

    public static IReadOnlyDictionary<string, ThemeSettings> All { get; } = BuildAll();

    public static IReadOnlyList<ThemeChoice> Choices { get; } =
        Keys.Select(key => new ThemeChoice(key, DisplayName(key)))
            .Append(new ThemeChoice(CustomKey, DisplayName(CustomKey)))
            .ToList();

    public static string DisplayName(string? key) => (key ?? "").Trim().ToLowerInvariant() switch
    {
        "graphite" => "Графит",
        "light" => "Светлая",
        "glass" => "Стекло",
        "razer" => "Razer",
        "minimal" => "Минимальная",
        "midnight" => "Полночь",
        "paper" => "Бумага",
        "ember" => "Угли",
        "ocean" => "Океан",
        "contrast" => "Контраст",
        "custom" => "Своя",
        _ => "Своя"
    };

    public static bool TryGet(string? key, out ThemeSettings preset)
    {
        preset = null!;
        if (string.IsNullOrWhiteSpace(key))
            return false;
        if (All.TryGetValue(key.Trim(), out var found))
        {
            preset = found;
            return true;
        }

        return false;
    }

    public static string CanonicalKey(string? key)
    {
        if (TryGet(key, out var preset))
            return preset.Preset;
        return CustomKey;
    }

    public static ThemeSettings Clone(ThemeSettings source) => new()
    {
        Preset = source.Preset,
        Background = source.Background,
        Foreground = source.Foreground,
        Muted = source.Muted,
        Accent = source.Accent,
        Low = source.Low,
        Mid = source.Mid,
        High = source.High,
        Charging = source.Charging,
        Opacity = source.Opacity,
        CornerRadius = source.CornerRadius,
        Scale = source.Scale,
        FontSize = source.FontSize,
        ShowBorder = source.ShowBorder,
        Border = source.Border
    };

    public static void NormalizeLoaded(ThemeSettings theme)
    {
        if (string.IsNullOrWhiteSpace(theme.Preset))
            theme.Preset = "graphite";
        else if (TryGet(theme.Preset, out var preset))
            theme.Preset = preset.Preset;
    }

    private static Dictionary<string, ThemeSettings> BuildAll()
    {
        var all = new Dictionary<string, ThemeSettings>(StringComparer.OrdinalIgnoreCase)
        {
            ["graphite"] = new ThemeSettings(),
            ["light"] = new ThemeSettings
            {
                Preset = "light",
                Background = "#F2F7F8FA",
                Foreground = "#1B1F24",
                Muted = "#5C6770",
                Accent = "#0B6B49",
                Low = "#C62828",
                Mid = "#8A5A00",
                High = "#0B6B49",
                Charging = "#185EAA",
                Border = "#22000000",
                Opacity = 0.96
            },
            ["glass"] = new ThemeSettings
            {
                Preset = "glass",
                Background = "#66101418",
                Foreground = "#F7FBFF",
                Muted = "#C5D0DA",
                Accent = "#9BE7C4",
                Border = "#55FFFFFF",
                Opacity = 0.78,
                CornerRadius = 14
            },
            ["razer"] = new ThemeSettings
            {
                Preset = "razer",
                Background = "#E60B0F0C",
                Foreground = "#E8FFE8",
                Muted = "#8FBF8F",
                Accent = "#44D62C",
                High = "#44D62C",
                Charging = "#6CB6FF",
                Border = "#3344D62C"
            },
            ["minimal"] = new ThemeSettings
            {
                Preset = "minimal",
                Background = "#00000000",
                Foreground = "#F4F6F8",
                Muted = "#C8D0D8",
                ShowBorder = false,
                Opacity = 1,
                CornerRadius = 0
            },
            ["midnight"] = new ThemeSettings
            {
                Preset = "midnight",
                Background = "#F00B1224",
                Foreground = "#EEF3FF",
                Muted = "#A8B6D4",
                Accent = "#4ED4A0",
                Low = "#FF7B8A",
                Mid = "#F2C14E",
                High = "#4ED4A0",
                Charging = "#7EB6FF",
                Border = "#334A6A9A",
                Opacity = 0.96,
                CornerRadius = 10
            },
            ["paper"] = new ThemeSettings
            {
                Preset = "paper",
                Background = "#F7FBF7F2",
                Foreground = "#2A241C",
                Muted = "#6A6158",
                Accent = "#1B6B45",
                Low = "#C23030",
                Mid = "#8F5A00",
                High = "#1B6B45",
                Charging = "#1A5A9E",
                Border = "#332A241C",
                Opacity = 0.97,
                CornerRadius = 10
            },
            ["ember"] = new ThemeSettings
            {
                Preset = "ember",
                Background = "#F21A100C",
                Foreground = "#FFF6EE",
                Muted = "#D2B49A",
                Accent = "#FF8A4C",
                Low = "#FF6A58",
                Mid = "#F0B429",
                High = "#5ED48A",
                Charging = "#6CB6FF",
                Border = "#33FF8A4C",
                Opacity = 0.96,
                CornerRadius = 10
            },
            ["ocean"] = new ThemeSettings
            {
                Preset = "ocean",
                Background = "#F20A1C24",
                Foreground = "#EAF8F7",
                Muted = "#9BC4C8",
                Accent = "#3DDC97",
                Low = "#FF7A7A",
                Mid = "#F2C14E",
                High = "#3DDC97",
                Charging = "#6BB8FF",
                Border = "#3340A0B0",
                Opacity = 0.96,
                CornerRadius = 10
            },
            ["contrast"] = new ThemeSettings
            {
                Preset = "contrast",
                Background = "#FF000000",
                Foreground = "#FFFFFF",
                Muted = "#E0E0E0",
                Accent = "#00E676",
                Low = "#FF5252",
                Mid = "#FFD54F",
                High = "#00E676",
                Charging = "#40C4FF",
                Border = "#FFFFFFFF",
                Opacity = 1,
                CornerRadius = 8
            }
        };
        return all;
    }
}
