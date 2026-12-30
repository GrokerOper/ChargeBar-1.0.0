namespace ChargeBar.Core;

public static class DeviceKindClassifier
{
    public static DeviceKind FromName(string? name, DeviceKind fallback = DeviceKind.Generic)
    {
        if (string.IsNullOrWhiteSpace(name))
            return fallback;

        var n = name.ToLowerInvariant();
        if (ContainsAny(n, "blackshark", "headset", "headphone", "наушник", "buds", "airpods", "earbuds", "гарнитур"))
            return DeviceKind.Headset;
        if (ContainsAny(n, "keyboard", "клавиатур", "spirit", "katana", "keychron"))
            return DeviceKind.Keyboard;
        if (ContainsAny(n, "mouse", "мыш", "deathadder", "viper", "basilisk"))
            return DeviceKind.Mouse;
        if (ContainsAny(n, "gamepad", "controller", "xbox", "dualsense", "dualshock", "геймпад"))
            return DeviceKind.Gamepad;
        return fallback;
    }

    public static string DefaultIcon(DeviceKind kind) => kind switch
    {
        DeviceKind.Headset => "headset",
        DeviceKind.Keyboard => "keyboard",
        DeviceKind.Mouse => "mouse",
        DeviceKind.Gamepad => "gamepad",
        _ => "generic"
    };

    private static bool ContainsAny(string haystack, params string[] needles) =>
        needles.Any(haystack.Contains);
}
