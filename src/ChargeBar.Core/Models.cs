namespace ChargeBar.Core;

public enum DeviceKind
{
    Headset,
    Keyboard,
    Mouse,
    Gamepad,
    Generic
}

public enum LinkState
{
    Online,
    Sleeping,
    Offline
}

public sealed class DeviceObservation
{
    public required string Id { get; init; }
    public required string Name { get; init; }
    public DeviceKind Kind { get; init; } = DeviceKind.Generic;
    public string Transport { get; init; } = "";
    public int? Percent { get; init; }
    public bool? Charging { get; init; }
    public bool Connected { get; init; } = true;
    public string Source { get; init; } = "";
    public string? HardwareKey { get; init; }
}

public sealed class KnownDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string? Nickname { get; set; }
    public DeviceKind Kind { get; set; } = DeviceKind.Generic;
    public string Transport { get; set; } = "";
    public int? Percent { get; set; }
    public bool? Charging { get; set; }
    public LinkState State { get; set; } = LinkState.Offline;
    public DateTimeOffset? LastSeen { get; set; }
    public DateTimeOffset? LastBatteryAt { get; set; }
    public string Source { get; set; } = "";
    public string? HardwareKey { get; set; }
    public bool Hidden { get; set; }
    public int Order { get; set; }
    public string Icon { get; set; } = "auto";
    public string? CustomIconPath { get; set; }

    public string DisplayName => string.IsNullOrWhiteSpace(Nickname) ? Name : Nickname!;
}

public sealed class DeviceOverride
{
    public string? Nickname { get; set; }
    public bool Hidden { get; set; }
    public int Order { get; set; }
    public string Icon { get; set; } = "auto";
    public string? CustomIconPath { get; set; }
}

public sealed class ThemeSettings
{
    public string Preset { get; set; } = "graphite";
    public string Background { get; set; } = "#E6121418";
    public string Foreground { get; set; } = "#F4F6F8";
    public string Muted { get; set; } = "#9AA3AD";
    public string Accent { get; set; } = "#7CDBB0";
    public string Low { get; set; } = "#FF6B6B";
    public string Mid { get; set; } = "#F0C14A";
    public string High { get; set; } = "#7CDBB0";
    public string Charging { get; set; } = "#6CB6FF";
    public double Opacity { get; set; } = 0.94;
    public double CornerRadius { get; set; } = 10;
    public double Scale { get; set; } = 1;
    public double FontSize { get; set; } = 12;
    public bool ShowBorder { get; set; } = true;
    public string Border { get; set; } = "#33FFFFFF";
}

public sealed class AppSettings
{
    public int Version { get; set; } = 1;
    public bool AutoStart { get; set; } = true;
    public bool KeepOfflineDevices { get; set; } = true;
    public bool ShowNames { get; set; }
    public bool ShowPercent { get; set; } = true;
    public bool ShowIcons { get; set; } = true;
    public bool ShowBatteryBar { get; set; }
    public bool ShowCharging { get; set; } = true;
    public bool Compact { get; set; } = true;
    public int PollSeconds { get; set; } = 8;
    public int LowThreshold { get; set; } = 20;
    public int MidThreshold { get; set; } = 45;
    public int WeatherReservePx { get; set; } = 188;
    public int OffsetX { get; set; } = 8;
    public int OffsetY { get; set; } = 0;
    public bool LockPosition { get; set; } = true;
    public string Layout { get; set; } = "chips";
    public ThemeSettings Theme { get; set; } = new();
    public Dictionary<string, DeviceOverride> Devices { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    public List<KnownDevice> Remembered { get; set; } = new();
}

public static class ThemePresets
{
    public static IReadOnlyDictionary<string, ThemeSettings> All { get; } =
        new Dictionary<string, ThemeSettings>(StringComparer.OrdinalIgnoreCase)
        {
            ["graphite"] = new ThemeSettings(),
            ["light"] = new ThemeSettings
            {
                Preset = "light",
                Background = "#F2F7F8FA",
                Foreground = "#1B1F24",
                Muted = "#5C6770",
                Accent = "#0F8A5F",
                Low = "#D64545",
                Mid = "#B8860B",
                High = "#0F8A5F",
                Charging = "#1D6FBF",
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
                Charging = "#44D62C",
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
            }
        };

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
}
