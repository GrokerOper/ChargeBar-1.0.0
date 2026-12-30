namespace ChargeBar.Core;

public static class DeviceKindClassifier
{
    public static DeviceKind FromName(string? name, DeviceKind fallback = DeviceKind.Generic)
    {
        if (string.IsNullOrWhiteSpace(name))
            return fallback;

        var n = name.ToLowerInvariant();
        if (ContainsAny(n, "blackshark", "headset", "headphone", "наушник", "buds", "airpods", "earbuds", "гарнитур", "arctis", "cloud ii", "cloud alpha", "cloud iii", "cloud flight", "virtuoso", "inzone", "pulse 3d", "gamebuds"))
            return DeviceKind.Headset;
        if (ContainsAny(n, "keyboard", "клавиатур", "spirit", "katana", "keychron", "blackwidow", "deathstalker"))
            return DeviceKind.Keyboard;
        if (ContainsAny(n, "mouse", "мыш", "deathadder", "viper", "basilisk", "naga", "orochi", "aerox"))
            return DeviceKind.Mouse;
        if (ContainsAny(n, "gamepad", "controller", "xbox", "dualsense", "dualshock", "геймпад", "8bitdo", "joy-con", "joycon", "switch pro"))
            return DeviceKind.Gamepad;
        return fallback;
    }

    public static DeviceKind FromHardware(int vid, int pid, string? name, IEnumerable<uint>? usages = null, DeviceKind fallback = DeviceKind.Generic)
    {
        var named = FromName(name, DeviceKind.Generic);
        if (named != DeviceKind.Generic)
            return named;

        if (vid == 0x05AC && pid is 0x024F or 0x0256)
            return DeviceKind.Keyboard;
        if (vid == 0x2EA8 && pid == 0x2203)
            return DeviceKind.Mouse;
        if (vid == 0x054C && (Protocols.PlayStationBatteryProtocol.DualSensePids.Contains(pid) || Protocols.PlayStationBatteryProtocol.DualShock4Pids.Contains(pid)))
            return DeviceKind.Gamepad;
        if (vid == 0x045E)
            return DeviceKind.Gamepad;
        var recognized = Protocols.GamingDeviceCatalog.KindOf(vid, pid);
        if (recognized != DeviceKind.Generic)
            return recognized;

        if (usages is not null)
        {
            var keyboard = false;
            var mouse = false;
            var gamepad = false;
            foreach (var usage in usages)
            {
                var page = usage >> 16;
                var id = usage & 0xFFFF;
                if (page == 0x0001 && id == 0x0006) keyboard = true;
                if (page == 0x0001 && id == 0x0002) mouse = true;
                if (page == 0x0001 && id is 0x0004 or 0x0005 or 0x0008) gamepad = true;
            }

            if (gamepad) return DeviceKind.Gamepad;
            if (keyboard) return DeviceKind.Keyboard;
            if (mouse) return DeviceKind.Mouse;
        }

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
