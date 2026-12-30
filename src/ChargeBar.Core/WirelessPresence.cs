namespace ChargeBar.Core;

public static class WirelessPresence
{
    public static readonly HashSet<(int Vid, int Pid)> KnownPresentWithoutPercent =
    [
        (0x05AC, 0x024F),
        (0x05AC, 0x0256),
        (0x2EA8, 0x2203)
    ];

    public static bool IsKnownUndocumented(int vid, int pid) =>
        KnownPresentWithoutPercent.Contains((vid, pid));

    public static bool ShouldShow(
        int vid,
        int pid,
        string? name,
        DeviceKind kind,
        bool hasBatteryUsage,
        bool keyboardAndMouse)
    {
        if (IsKnownUndocumented(vid, pid))
            return true;
        if (hasBatteryUsage && kind != DeviceKind.Generic)
            return true;
        if (keyboardAndMouse && LooksWireless(name))
            return true;
        if (kind is DeviceKind.Headset or DeviceKind.Keyboard or DeviceKind.Mouse or DeviceKind.Gamepad
            && LooksWireless(name))
            return true;
        if (vid == 0x1532 && Protocols.RazerClassicCatalog.IsClassicBatteryPid(pid))
            return true;
        if (vid == 0x1038 && Protocols.SteelSeriesBatteryProtocol.IsKnown(pid))
            return true;
        if (vid == 0x1B1C && (Protocols.CorsairBatteryProtocol.VoidPids.Contains(pid) || Protocols.CorsairBatteryProtocol.Hs80Pids.Contains(pid)))
            return true;
        if (vid is 0x03F0 or 0x0951 && LooksWireless(name))
            return true;
        if (vid == 0x054C && (Protocols.PlayStationBatteryProtocol.DualSensePids.Contains(pid) || Protocols.PlayStationBatteryProtocol.DualShock4Pids.Contains(pid)))
            return true;
        if (Protocols.GamingDeviceCatalog.IsRecognized(vid, pid))
            return true;
        return false;
    }

    public static bool LooksWireless(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return false;
        var n = name.ToLowerInvariant();
        return n.Contains("wireless") || n.Contains("2.4") || n.Contains("bluetooth")
               || n.Contains("receiver") || n.Contains("dongle") || n.Contains("hyperspeed")
               || n.Contains("lightspeed") || n.Contains("blackshark") || n.Contains("ardor")
               || n.Contains("spirit");
    }

    public static string PresentName(int vid, int pid, string name)
    {
        if (!string.IsNullOrWhiteSpace(name) && name is not "2.4G Wireless Receiver")
            return name;
        return (vid, pid) switch
        {
            (0x05AC, 0x024F) => "Wireless Gaming Keyboard",
            (0x05AC, 0x0256) => "ARDOR GAMING Spirit",
            (0x2EA8, 0x2203) => "Wings Tech Gaming Mouse",
            (0x054C, 0x0D5E) => "Sony PULSE 3D",
            (0x054C, 0x0EBF) => "Sony INZONE H5",
            (0x054C, 0x0FA8) => "Sony INZONE H9 II",
            (0x054C, 0x0EC2) => "Sony INZONE Buds",
            (0x046D, 0x0AF7) => "Logitech G PRO X 2 LIGHTSPEED",
            (0x0951, 0x16C4) or (0x0951, 0x1723) => "HyperX Cloud Flight",
            _ => string.IsNullOrWhiteSpace(name) ? $"HID {vid:X4}:{pid:X4}" : name
        };
    }
}
