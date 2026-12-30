namespace ChargeBar.Core.Protocols;

/// <summary>
/// Battery layouts published by SDL, the Linux HID drivers and HeadsetControl.
/// A parser returns a percent only when that published reply carries one.
/// </summary>
public static class EightBitDoBatteryProtocol
{
    public const int VendorId = 0x2DC8;
    public const byte BluetoothEnhancedReport = 0x01;
    public const byte OrdinaryReport = 0x03;
    public const byte UsbEnhancedReport = 0x04;
    public const int BatteryByte = 14;
    public const int Ultimate2ReportLength = 34;

    // SDL usb_ids.h and SDL_hidapi_8bitdo.c.
    public static readonly HashSet<int> ProductIds =
    [
        0x6000, 0x6100, 0x6001, 0x6101, 0x6002, 0x6102,
        0x6003, 0x6006, 0x6009,
        0x6011, 0x6012,
        0x301B, 0x301C, 0x301D,
        0x202F, 0x2067
    ];

    // SDL reads a battery only after enhanced mode, and Ultimate 2C never
    // sets powerstate_supported. ChargeBar does not send feature report 0x06.
    public static readonly HashSet<int> BatteryReportPids =
    [
        0x6000, 0x6100, 0x6001, 0x6101, 0x6002, 0x6102,
        0x6003, 0x6006, 0x6009,
        0x6011, 0x6012,
        0x202F, 0x2067
    ];

    public static bool Matches(int vendorId, int productId) =>
        vendorId == VendorId && ProductIds.Contains(productId);

    public static bool CanReadPercent(int productId) => BatteryReportPids.Contains(productId);

    /// <summary>
    /// SDL reads bits 0-6 of byte 14 as a percent and bit 7 as charging,
    /// and only from enhanced reports 0x01 and 0x04. Report 0x03 is the
    /// ordinary report. Ultimate 2 carries that byte only on 34-byte reports.
    /// Level 0 is accepted only while the charging bit is set, because a
    /// padded report is otherwise indistinguishable from an empty battery.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> report, int productId, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (!CanReadPercent(productId) || report.Length <= BatteryByte)
            return false;
        if (report[0] is not (BluetoothEnhancedReport or UsbEnhancedReport))
            return false;
        if (productId is 0x6011 or 0x6012 && report.Length < Ultimate2ReportLength)
            return false;

        var raw = report[BatteryByte];
        var level = raw & 0x7F;
        charging = (raw & 0x80) != 0;
        if (level > 100)
            return false;
        if (level == 0 && !charging)
            return false;

        percent = level;
        return true;
    }
}

public static class NintendoSwitchBatteryProtocol
{
    public const int VendorId = 0x057E;

    // Linux hid-ids.h and hid-nintendo.c. These controllers report a capacity
    // level, and the driver does not publish that level as a percent.
    public static readonly HashSet<int> ProductIds =
    [
        0x2006, 0x2007, 0x2008, 0x2009, 0x200E,
        0x2066, 0x2067, 0x2068, 0x2069, 0x2073
    ];

    public static bool Matches(int vendorId, int productId) =>
        vendorId == VendorId && ProductIds.Contains(productId);
}

public static class SonyPulse3dProtocol
{
    public const int VendorId = 0x054C;
    public const int ProductId = 0x0D5E;
    public const int UsagePage = 0xFF01;
    public const int UsageId = 0x0020;
    public const byte StatusReportId = 0xB0;
    public const byte ChargingMarker = 0x80;
    public const byte ConnectedFlag = 0x08;

    public static bool Matches(int vendorId, int productId) =>
        vendorId == VendorId && productId == ProductId;

    /// <summary>
    /// HeadsetControl: the dongle sends report 0xB0 only when status changes.
    /// Byte 3 is 0-100 in steps of 10, or 0x80 while charging. 0x80 is not a percent.
    /// The dongle rejects writes, so this parser only reads.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> report, out int? percent, out bool charging, out bool connected)
    {
        percent = null;
        charging = false;
        connected = false;
        if (report.Length < 8 || report[0] != StatusReportId)
            return false;

        connected = (report[4] & ConnectedFlag) != 0;
        if (!connected)
            return true;

        if (report[3] == ChargingMarker)
        {
            charging = true;
            return true;
        }

        if (report[3] > 100)
            return false;

        percent = report[3];
        return true;
    }
}

public static class SonyInzoneProtocol
{
    public const int VendorId = 0x054C;
    public const int UsagePage = 0xFF04;
    public const int ReportLength = 64;
    public const byte ReportId = 0x02;

    public static readonly HashSet<int> ProductIds = [0x0EBF, 0x0FA8];

    public static bool Matches(int vendorId, int productId) =>
        vendorId == VendorId && ProductIds.Contains(productId);

    /// <summary>
    /// HeadsetControl Sony INZONE HCI-over-HID GET of battery event 0x04.
    /// Only this battery query is built.
    /// </summary>
    public static byte[] BatteryQuery(ushort transactionId = 2)
    {
        var buf = new byte[ReportLength];
        buf[0] = ReportId;
        buf[1] = 12;
        buf[2] = 0x01;
        buf[3] = 0x00;
        buf[4] = 0xFC;
        buf[5] = 8;
        buf[6] = 0x96;
        buf[7] = 0xC3;
        buf[8] = 0x41;
        buf[9] = 0x04;
        buf[10] = 0x01;
        buf[11] = (byte)(transactionId & 0xFF);
        buf[12] = (byte)(transactionId >> 8);
        var sum = 0;
        for (var i = 6; i <= 12; i++)
            sum += buf[i];
        buf[13] = (byte)(sum & 0xFF);
        return buf;
    }

    public static bool TryParseBattery(ReadOnlySpan<byte> reply, ushort transactionId, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (reply.Length < 16 || reply[0] != ReportId)
            return false;

        var hidLength = reply[1];
        if (hidLength < 14 || hidLength > ReportLength - 2 || reply.Length <= hidLength + 1)
            return false;
        if (reply[2] != 0x04 || reply[3] != 0xFF || reply[5] != 0x00)
            return false;
        if (reply[6] != 0x96 || reply[7] != 0xC3)
            return false;
        if ((reply[8] >> 4) != 0x01)
            return false;
        if (reply[9] != 0x04 || reply[10] != 0x10)
            return false;
        var tid = (ushort)(reply[11] | (reply[12] << 8));
        if (tid != transactionId)
            return false;

        var sum = 0;
        for (var i = 5; i <= hidLength; i++)
            sum += reply[i];
        if ((byte)(sum & 0xFF) != reply[hidLength + 1])
            return false;

        var charger = reply[13];
        var level = reply[14];
        if (level == 0xFF || level > 100)
            return false;

        percent = level;
        charging = charger != 0;
        return true;
    }
}

public static class SonyInzoneBudsProtocol
{
    public const int VendorId = 0x054C;
    public const int ProductId = 0x0EC2;
    public const byte ReportId = 0x02;
    public const byte BatteryType = 0x12;
    public const byte BatterySubtype = 0x04;

    public static bool Matches(int vendorId, int productId) =>
        vendorId == VendorId && productId == ProductId;

    /// <summary>
    /// HeadsetControl: unsolicited report 0x02 with bytes 1-2 equal to 0x12 0x04.
    /// Right bud is byte 14, left bud is byte 16. The lower of the two is kept.
    /// Checksum is byte 19 = (byte 14 + byte 16 + 117) mod 256.
    /// </summary>
    public static bool TryParse(ReadOnlySpan<byte> report, out int percent)
    {
        percent = 0;
        if (report.Length < 20 || report[0] != ReportId)
            return false;
        if (report[1] != BatteryType || report[2] != BatterySubtype)
            return false;

        var right = report[14];
        var left = report[16];
        if (right > 100 || left > 100)
            return false;
        if (report[19] != (byte)((right + left + 117) & 0xFF))
            return false;

        percent = Math.Min(left, right);
        return true;
    }
}

public static class GamingDeviceCatalog
{
    public static readonly HashSet<int> HyperXFlightPids = [0x16C4, 0x1723];
    public static readonly HashSet<int> LogitechProX2Pids = [0x0AF7];
    public static readonly HashSet<int> SteelSeriesNameOnlyPids = [0x1290, 0x12E0, 0x12E5];
    public static readonly HashSet<int> CorsairNameOnlyPids = [0x2A08, 0x2A02, 0x0A97];

    public static bool IsHyperXFlight(int vendorId, int productId) =>
        vendorId == 0x0951 && HyperXFlightPids.Contains(productId);

    public static bool IsLogitechProX2(int vendorId, int productId) =>
        vendorId == 0x046D && LogitechProX2Pids.Contains(productId);

    public static bool IsRecognized(int vendorId, int productId) =>
        EightBitDoBatteryProtocol.Matches(vendorId, productId)
        || NintendoSwitchBatteryProtocol.Matches(vendorId, productId)
        || SonyPulse3dProtocol.Matches(vendorId, productId)
        || SonyInzoneProtocol.Matches(vendorId, productId)
        || SonyInzoneBudsProtocol.Matches(vendorId, productId)
        || IsHyperXFlight(vendorId, productId)
        || IsLogitechProX2(vendorId, productId)
        || (vendorId == 0x1038 && (SteelSeriesBatteryProtocol.IsKnown(productId) || SteelSeriesNameOnlyPids.Contains(productId)))
        || (vendorId == 0x1B1C && CorsairBatteryProtocol.IsKnown(productId))
        || (vendorId == 0x1532 && RazerClassicCatalog.IsClassicBatteryPid(productId));

    public static DeviceKind KindOf(int vendorId, int productId)
    {
        if (EightBitDoBatteryProtocol.Matches(vendorId, productId)
            || NintendoSwitchBatteryProtocol.Matches(vendorId, productId))
            return DeviceKind.Gamepad;
        if (SonyPulse3dProtocol.Matches(vendorId, productId)
            || SonyInzoneProtocol.Matches(vendorId, productId)
            || SonyInzoneBudsProtocol.Matches(vendorId, productId)
            || IsHyperXFlight(vendorId, productId)
            || IsLogitechProX2(vendorId, productId)
            || (vendorId == 0x1038 && (SteelSeriesBatteryProtocol.IsKnown(productId) || SteelSeriesNameOnlyPids.Contains(productId)))
            || (vendorId == 0x1B1C && CorsairBatteryProtocol.IsKnown(productId)))
            return DeviceKind.Headset;
        if (vendorId == 0x1532 && RazerClassicCatalog.IsClassicBatteryPid(productId))
            return productId is >= 0x0200 and < 0x0300 ? DeviceKind.Keyboard : DeviceKind.Mouse;
        return DeviceKind.Generic;
    }
}
