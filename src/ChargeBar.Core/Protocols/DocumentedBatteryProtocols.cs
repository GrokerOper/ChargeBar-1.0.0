namespace ChargeBar.Core.Protocols;

/// <summary>
/// Parsers for battery layouts published by OpenRazer, HeadsetControl,
/// HaloBattery, BatteryHub and the USB HID / Linux controller drivers.
/// Each method accepts only the documented reply shape.
/// </summary>
public static class HidBatteryStrength
{
    public const uint Usage = 0x00060020;

    public static bool TryFindFeature(ReadOnlySpan<byte> descriptor, out HidBatteryField field)
    {
        field = default;
        var globals = new HidGlobals();
        var stack = new Stack<HidGlobals>();
        var usages = new List<uint>();
        uint? usageMin = null;
        uint? usageMax = null;
        var offsets = new Dictionary<(byte ReportId, int Tag), int>();
        var i = 0;
        while (i < descriptor.Length)
        {
            var prefix = descriptor[i];
            if (prefix == 0xFE)
            {
                if (i + 1 >= descriptor.Length)
                    return false;
                i += 3 + descriptor[i + 1];
                continue;
            }

            var sizeCode = prefix & 0x03;
            var size = sizeCode == 3 ? 4 : sizeCode;
            if (i + 1 + size > descriptor.Length)
                return false;
            var raw = ReadItem(descriptor.Slice(i + 1, size));
            var type = (prefix >> 2) & 0x03;
            var tag = prefix >> 4;
            i += 1 + size;

            if (type == 1)
            {
                switch (tag)
                {
                    case 0x0: globals.UsagePage = raw; break;
                    case 0x1: globals.LogicalMin = Signed(raw, size); break;
                    case 0x2: globals.LogicalMax = Signed(raw, size); break;
                    case 0x7: globals.ReportSize = (int)raw; break;
                    case 0x8: globals.ReportId = (byte)raw; break;
                    case 0x9: globals.ReportCount = (int)raw; break;
                    case 0xA: stack.Push(globals); break;
                    case 0xB:
                        if (stack.Count > 0)
                            globals = stack.Pop();
                        break;
                }
                continue;
            }

            if (type == 2)
            {
                var usage = size == 4 ? raw : (globals.UsagePage << 16) | (raw & 0xFFFF);
                if (tag == 0x0)
                    usages.Add(usage);
                else if (tag == 0x1)
                    usageMin = usage;
                else if (tag == 0x2)
                    usageMax = usage;
                continue;
            }

            // Collection items are main items: they consume the pending local usages.
            if (type == 0 && tag is 0xA or 0xC)
            {
                usages.Clear();
                usageMin = null;
                usageMax = null;
                continue;
            }

            if (type != 0 || tag is not (0x8 or 0x9 or 0xB))
                continue;

            var key = (globals.ReportId, tag);
            offsets.TryGetValue(key, out var bit);
            var count = Math.Max(globals.ReportCount, 0);
            var reportSize = Math.Max(globals.ReportSize, 0);
            if (tag != 0x9 && (raw & 0x01) == 0)
            {
                for (var n = 0; n < count; n++)
                {
                    var usage = UsageAt(usages, usageMin, usageMax, n);
                    if (usage == Usage && tag == 0xB && reportSize is > 0 and <= 16)
                    {
                        field = new HidBatteryField(globals.ReportId, bit + n * reportSize, reportSize, globals.LogicalMin, globals.LogicalMax);
                        return field.LogicalMax > field.LogicalMin;
                    }
                }
            }

            offsets[key] = bit + count * reportSize;
            usages.Clear();
            usageMin = null;
            usageMax = null;
        }

        return false;
    }

    public static bool TryReadPercent(ReadOnlySpan<byte> featureReport, HidBatteryField field, out int percent)
    {
        percent = 0;
        if (featureReport.Length == 0)
            return false;

        ReadOnlySpan<byte> data;
        if (field.ReportId != 0)
        {
            if (featureReport[0] != field.ReportId)
                return false;
            data = featureReport[1..];
        }
        else if (featureReport.Length > 1 && featureReport[0] == 0)
        {
            data = featureReport[1..];
        }
        else
        {
            data = featureReport;
        }

        if (field.BitSize is <= 0 or > 16)
            return false;
        var endBit = field.BitOffset + field.BitSize;
        if (endBit > data.Length * 8)
            return false;

        var raw = 0;
        for (var b = 0; b < field.BitSize; b++)
        {
            var bit = field.BitOffset + b;
            if (((data[bit / 8] >> (bit % 8)) & 1) != 0)
                raw |= 1 << b;
        }

        if (raw < field.LogicalMin || raw > field.LogicalMax)
            return false;
        percent = (int)Math.Round((raw - field.LogicalMin) * 100.0 / (field.LogicalMax - field.LogicalMin));
        return percent is >= 0 and <= 100;
    }

    private static uint UsageAt(List<uint> usages, uint? usageMin, uint? usageMax, int index)
    {
        if (usages.Count > 0)
            return usages[Math.Min(index, usages.Count - 1)];
        if (usageMin is uint min && usageMax is uint max)
            return Math.Min(min + (uint)index, max);
        return 0;
    }

    private static uint ReadItem(ReadOnlySpan<byte> data)
    {
        uint value = 0;
        for (var i = 0; i < data.Length; i++)
            value |= (uint)data[i] << (8 * i);
        return value;
    }

    private static int Signed(uint raw, int size) => size switch
    {
        1 => (sbyte)raw,
        2 => (short)raw,
        4 => (int)raw,
        _ => (int)raw
    };

    private struct HidGlobals
    {
        public uint UsagePage;
        public int LogicalMin;
        public int LogicalMax;
        public int ReportSize;
        public int ReportCount;
        public byte ReportId;
    }
}

public readonly record struct HidBatteryField(byte ReportId, int BitOffset, int BitSize, int LogicalMin, int LogicalMax);

public static class SteelSeriesBatteryProtocol
{
    public static readonly HashSet<int> Arctis7Pids = [0x1260, 0x12AD, 0x1252];
    public static readonly HashSet<int> Arctis1Pids = [0x12B3, 0x12B6, 0x12D7, 0x12D5];
    public static readonly HashSet<int> Arctis9Pids = [0x12C2, 0x12C4];
    public static readonly HashSet<int> Nova5Pids = [0x2232, 0x2253, 0x2269, 0x226D];
    public static readonly HashSet<int> Nova7DiscretePids = [0x2202, 0x2206, 0x220A, 0x223A, 0x227A, 0x22A4];
    public static readonly HashSet<int> Nova7PercentPids = [0x22A1, 0x227E, 0x2258, 0x229E, 0x22AD, 0x22A9, 0x22A5, 0x22A7, 0x2298];
    public static readonly HashSet<int> Arctis7PlusPids = [0x220E, 0x2212, 0x2216, 0x2236];
    public static readonly HashSet<int> GameBudsPids = [0x230A];

    public static byte[] Arctis7Query() => [0x06, 0x18];
    public static byte[] Arctis1Query() => [0x06, 0x12];
    public static byte[] Arctis9Query() => [0x00, 0x20];
    public static byte[] NovaQuery() => [0x00, 0xB0];

    public static bool TryParseArctis7(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        var data = Align(reply, 0x06);
        if (data.Length < 3 || data[0] != 0x06 || data[1] != 0x18)
            return false;
        percent = data[2];
        return percent is >= 0 and <= 100;
    }

    public static bool TryParseArctis1(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        var data = Align(reply, 0x06);
        if (data.Length < 4 || data[0] != 0x06)
            return false;
        if (data[2] == 0x01)
            return false;
        percent = data[3];
        return percent is >= 0 and <= 100;
    }

    public static bool TryParseArctis9(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        // HeadsetControl indexes the 12-byte reply directly: level at byte 3, charging at byte 4.
        // A leading 0 is accepted only when Windows prefixes the report id and the level then sits at byte 4.
        if (TryArctis9(reply, 3, out percent, out charging))
            return true;
        if (reply.Length > 0 && reply[0] == 0x00)
            return TryArctis9(reply, 4, out percent, out charging);
        return false;
    }

    public static bool TryParseNova5(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var data = NovaPayload(reply);
        if (data.Length < 5 || data[1] == 0x02)
            return false;
        percent = data[3];
        charging = data[4] == 0x01;
        return percent is >= 0 and <= 100;
    }

    public static bool TryParseNova7(ReadOnlySpan<byte> reply, int productId, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var data = NovaPayload(reply);
        if (data.Length < 4 || data[3] == 0x00)
            return false;
        charging = data[3] is 0x01 or 0x02;
        if (Nova7DiscretePids.Contains(productId))
        {
            if (data[2] > 4)
                return false;
            percent = data[2] * 25;
            return true;
        }

        if (!Nova7PercentPids.Contains(productId))
            return false;
        percent = data[2];
        return percent is >= 0 and <= 100;
    }

    /// <summary>
    /// HeadsetControl Arctis 7+: status 0xB0, offline when data[1] is 0x01,
    /// level data[2] in 0-4, charging when data[3] is 0x01.
    /// The five steps are shown as 0, 25, 50, 75 and 100, the same scale
    /// already used for the discrete Nova 7 replies.
    /// </summary>
    public static bool TryParseArctis7Plus(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var data = NovaPayload(reply);
        if (data.Length < 4 || data[1] == 0x01 || data[2] > 4)
            return false;
        percent = data[2] * 25;
        charging = data[3] == 0x01;
        return true;
    }

    /// <summary>
    /// HeadsetControl GameBuds: active bud status is 0x03, percents are bytes 5 and 6.
    /// Only buds outside the case are used, and the lower percent is kept.
    /// </summary>
    public static bool TryParseGameBuds(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        var data = NovaPayload(reply);
        if (data.Length < 7)
            return false;

        int? level = null;
        if (data[3] == 0x03)
        {
            if (data[5] > 100)
                return false;
            level = data[5];
        }

        if (data[4] == 0x03)
        {
            if (data[6] > 100)
                return false;
            level = level is int current ? Math.Min(current, data[6]) : data[6];
        }

        if (level is not int chosen)
            return false;
        percent = chosen;
        return true;
    }

    public static bool IsKnown(int productId) =>
        Arctis7Pids.Contains(productId) || Arctis1Pids.Contains(productId) || Arctis9Pids.Contains(productId)
        || Nova5Pids.Contains(productId) || Nova7DiscretePids.Contains(productId) || Nova7PercentPids.Contains(productId)
        || Arctis7PlusPids.Contains(productId) || GameBudsPids.Contains(productId);

    private static ReadOnlySpan<byte> Align(ReadOnlySpan<byte> reply, byte reportId)
    {
        if (reply.Length > 1 && reply[0] == 0x00 && reply[1] == reportId)
            return reply[1..];
        return reply;
    }

    private static bool TryArctis9(ReadOnlySpan<byte> reply, int levelIndex, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (reply.Length <= levelIndex + 1)
            return false;
        var raw = reply[levelIndex];
        if (raw is < 0x64 or > 0x9A)
            return false;
        percent = (int)Math.Round((raw - 0x64) * 100.0 / (0x9A - 0x64));
        charging = reply[levelIndex + 1] == 0x01;
        return percent is >= 0 and <= 100;
    }

    private static ReadOnlySpan<byte> NovaPayload(ReadOnlySpan<byte> reply)
    {
        // Report id 0 is omitted by some stacks and prefixed by others. Strip it only when the status opcode follows.
        if (reply.Length > 1 && reply[0] == 0x00 && reply[1] == 0xB0)
            return reply[1..];
        return reply;
    }
}

public static class HyperXBatteryProtocol
{
    public static byte[] CloudAlphaQuery(byte command)
    {
        var report = new byte[31];
        report[0] = 0x21;
        report[1] = 0xBB;
        report[2] = command;
        return report;
    }

    public static bool TryParseCloudAlpha(ReadOnlySpan<byte> reply, byte command, out int value)
    {
        value = 0;
        var data = reply.Length > 0 && reply[0] == 0x00 ? reply[1..] : reply;
        if (data.Length < 4 || data[0] != 0x21 || data[1] != 0xBB || data[2] != command)
            return false;
        value = data[3];
        return command != 0x0B || value is >= 0 and <= 100;
    }

    public static byte[] CloudIiQuery(byte command)
    {
        var report = new byte[52];
        report[0] = 0x06;
        report[1] = 0xFF;
        report[2] = 0xBB;
        report[3] = command;
        return report;
    }

    public static bool TryParseCloudIiLevel(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        if (!CloudIiHeader(reply, 0x02, out var data) || data.Length < 8)
            return false;
        percent = data[7];
        return percent is >= 0 and <= 100;
    }

    public static bool TryParseCloudIiCharging(ReadOnlySpan<byte> reply, out bool charging)
    {
        charging = false;
        if (!CloudIiHeader(reply, 0x03, out var data) || data.Length < 5)
            return false;
        if (data[4] > 2)
            return false;
        charging = data[4] is 1 or 2;
        return true;
    }

    public static byte[] CloudIiiQuery(byte command)
    {
        var report = new byte[62];
        report[0] = 0x66;
        report[1] = command;
        return report;
    }

    public static bool TryParseCloudIiiLevel(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        var data = reply.Length > 0 && reply[0] == 0x00 ? reply[1..] : reply;
        if (data.Length < 5 || data[0] != 0x66)
            return false;
        if (data[1] is not (0x89 or 0x0D))
            return false;
        if (data[2] == 0 && data[3] == 0)
            return false;
        percent = data[4];
        return percent is >= 0 and <= 100;
    }

    public static bool TryParseCloudIiiCharging(ReadOnlySpan<byte> reply, out bool charging)
    {
        charging = false;
        var data = reply.Length > 0 && reply[0] == 0x00 ? reply[1..] : reply;
        if (data.Length < 3 || data[0] != 0x66 || data[1] is not (0x8A or 0x0C))
            return false;
        if (data[2] > 2)
            return false;
        charging = data[2] is 1 or 2;
        return true;
    }

    public static byte[] CloudIiiSQuery(byte command)
    {
        var report = new byte[64];
        report[0] = 0x0C;
        report[1] = 0x02;
        report[2] = 0x03;
        report[3] = 0x01;
        report[5] = command;
        return report;
    }

    public static bool TryParseCloudIiiS(ReadOnlySpan<byte> reply, byte command, out int value)
    {
        value = 0;
        if (reply.Length < 7 || reply[0] != 0x0C || reply[5] != command)
            return false;
        if (reply[6] == 0xFF)
            return false;
        value = reply[6];
        return command != 0x06 || value is >= 0 and <= 100;
    }

    public static byte[] KingstonCloudIiQuery(byte command)
    {
        var report = new byte[62];
        byte[] prefix = [0x06, 0x00, 0x02, 0x00, 0x9A, 0x00, 0x00, 0x68, 0x4A, 0x8E, 0x0A, 0x00, 0x00, 0x00, 0xBB];
        prefix.CopyTo(report, 0);
        report[15] = command;
        return report;
    }

    public static bool TryParseKingstonCloudIi(ReadOnlySpan<byte> reply, byte command, out int value)
    {
        value = 0;
        if (reply.Length < 8 || reply[0] != 0x0B || reply[2] != 0xBB || reply[3] != command)
            return false;
        value = command == 0x02 ? reply[7] : reply[4];
        if (command == 0x02)
            return value is >= 0 and <= 100;
        return value is 0 or 1 or 2;
    }

    private static bool CloudIiHeader(ReadOnlySpan<byte> reply, byte command, out ReadOnlySpan<byte> data)
    {
        data = reply.Length > 0 && reply[0] == 0x00 ? reply[1..] : reply;
        return data.Length >= 4 && data[0] == 0x06 && data[1] == 0xFF && data[2] == 0xBB && data[3] == command;
    }
}

public static class CorsairBatteryProtocol
{
    public static readonly HashSet<int> VoidPids =
    [
        0x1B1C, 0x1B27, 0x0A14, 0x0A16, 0x0A17, 0x0A1D, 0x0A1A,
        0x1B2A, 0x1B23, 0x1B29, 0x0A55, 0x0A51, 0x0A52, 0x0A38,
        0x0A4F, 0x0A2B, 0x0A75, 0x0A56
    ];

    public static readonly HashSet<int> Hs80Pids = [0x0A69, 0x0A6B];

    // HeadsetControl corsair_virtuoso_xt.hpp. Same Bragi GET as HS80.
    public static readonly HashSet<int> VirtuosoPids = [0x0A64, 0x0A62, 0x0A3E, 0x0A3D];

    // HeadsetControl corsair_void_v2w.hpp. The reply is not tagged with the
    // property it answers, so ChargeBar shows the headset and does not read a percent.
    public static readonly HashSet<int> VoidV2Pids = [0x2A08, 0x2A02, 0x0A97];

    public static bool IsKnown(int productId) =>
        VoidPids.Contains(productId) || Hs80Pids.Contains(productId)
        || VirtuosoPids.Contains(productId) || VoidV2Pids.Contains(productId);

    public static byte VirtuosoTarget(int productId) => productId == 0x0A62 ? (byte)0x08 : (byte)0x09;

    public static byte[] VoidQuery() => [0xC9, 0x64];

    public static bool TryParseVoid(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var data = reply.Length > 0 && reply[0] == 0x00 ? reply[1..] : reply;
        if (data.Length < 5 || data[0] != 0x64 || data[3] != 0xB1)
            return false;
        if (data[4] == 0)
            return false;
        if (data[4] is not (1 or 2 or 4 or 5))
            return false;
        percent = data[2] & 0x7F;
        charging = data[4] is 4 or 5;
        return percent is >= 0 and <= 100;
    }

    public static byte[] Hs80Query(byte target)
    {
        var report = new byte[64];
        report[0] = 0x02;
        report[1] = target;
        report[2] = 0x02;
        report[3] = 0x0F;
        return report;
    }

    public static bool TryParseHs80(ReadOnlySpan<byte> reply, byte target, out int percent)
    {
        percent = 0;
        if (reply.Length < 6 || reply[0] != 0x01)
            return false;
        var channel = (byte)(target - 0x08);
        if (reply[1] != channel || reply[2] != 0x02 || reply[3] != 0x00)
            return false;
        var tenths = reply[4] | (reply[5] << 8);
        if (tenths is < 0 or > 1000)
            return false;
        percent = (tenths + 5) / 10;
        return percent is >= 0 and <= 100;
    }
}

public static class PlayStationBatteryProtocol
{
    public static readonly HashSet<int> DualSensePids = [0x0CE6, 0x0DF2];
    public static readonly HashSet<int> DualShock4Pids = [0x05C4, 0x09CC, 0x0BA0];

    public static bool TryParse(ReadOnlySpan<byte> report, int productId, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (report.Length < 2)
            return false;

        int statusIndex;
        var dualSense = DualSensePids.Contains(productId);
        var dualShock = DualShock4Pids.Contains(productId);
        if (!dualSense && !dualShock)
            return false;

        if (dualSense && report[0] == 0x01 && report.Length >= 64)
            statusIndex = 53;
        else if (dualSense && report[0] == 0x31 && report.Length >= 78)
            statusIndex = 54;
        else if (dualShock && report[0] == 0x01 && report.Length >= 64)
            statusIndex = 30;
        else if (dualShock && report[0] == 0x11 && report.Length >= 78)
            statusIndex = 32;
        else
            return false;

        var status = report[statusIndex];
        if (dualSense)
            return ParseDualSense(status, out percent, out charging);
        return ParseDualShock4(status, out percent, out charging);
    }

    private static bool ParseDualSense(byte status, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var capacity = status & 0x0F;
        var state = status >> 4;
        if (state is 0x0A or 0x0B or 0x0F || capacity > 10)
            return false;
        percent = Math.Min(capacity * 10 + 5, 100);
        if (state == 0x02)
        {
            percent = 100;
            charging = false;
            return true;
        }

        charging = state == 0x01;
        return state is 0x00 or 0x01;
    }

    private static bool ParseDualShock4(byte status, out int percent, out bool charging)
    {
        percent = 0;
        charging = (status & 0x10) != 0;
        var capacity = status & 0x0F;
        if (!charging)
        {
            if (capacity > 10)
                return false;
            percent = capacity < 10 ? capacity * 10 + 5 : 100;
            return true;
        }

        if (capacity < 10)
            percent = capacity * 10 + 5;
        else if (capacity is 10 or 11)
            percent = 100;
        else
            return false;
        if (capacity == 11)
            charging = false;
        return true;
    }
}

public static class XboxBatteryProtocol
{
    public const byte TypeDisconnected = 0x00;
    public const byte TypeWired = 0x01;
    public const byte TypeAlkaline = 0x02;
    public const byte TypeNimh = 0x03;
    public const byte TypeUnknown = 0xFF;

    public const byte LevelEmpty = 0;
    public const byte LevelLow = 1;
    public const byte LevelMedium = 2;
    public const byte LevelFull = 3;

    /// <summary>
    /// XInput reports four documented charge states, not a measured percent.
    /// The mapping keeps those states visible: empty, low, medium, full.
    /// </summary>
    public static bool TryMap(byte batteryType, byte batteryLevel, out int percent)
    {
        percent = 0;
        if (batteryType is TypeDisconnected or TypeWired)
            return false;
        percent = batteryLevel switch
        {
            LevelEmpty => 0,
            LevelLow => 33,
            LevelMedium => 66,
            LevelFull => 100,
            _ => -1
        };
        return percent >= 0;
    }
}

public static class CompxBatteryProtocol
{
    public static byte[] Query(byte command)
    {
        var report = new byte[17];
        report[0] = 0x08;
        report[1] = command;
        var sum = 0;
        for (var i = 0; i < 16; i++)
            sum += report[i];
        report[16] = (byte)(0x55 - (sum & 0xFF));
        return report;
    }

    public static bool TryParseBattery(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var data = reply.Length >= 17 && reply[0] == 0x08 ? reply : reply;
        if (data.Length < 17 || data[0] != 0x08 || data[1] != 0x04)
            return false;
        var sum = 0;
        for (var i = 0; i < 16; i++)
            sum += data[i];
        if ((byte)(0x55 - (sum & 0xFF)) != data[16])
            return false;
        if (data[5] != 0x02)
            return false;
        percent = data[6];
        charging = data[7] == 1;
        return percent is >= 1 and <= 100;
    }

    public static bool LinkOnline(ReadOnlySpan<byte> reply)
    {
        var data = reply;
        if (data.Length < 17 || data[0] != 0x08 || data[1] != 0x03)
            return false;
        var sum = 0;
        for (var i = 0; i < 16; i++)
            sum += data[i];
        return (byte)(0x55 - (sum & 0xFF)) == data[16] && data[5] == 0x02;
    }
}

public static class GloriousBatteryProtocol
{
    public static readonly HashSet<int> ProductIds = [0x2022, 0x2024, 0x2023, 0x2025, 0x2011, 0x2013, 0x2012, 0x2014];

    public static byte[] BatteryQuery()
    {
        var report = new byte[65];
        report[3] = 0x02;
        report[4] = 0x02;
        report[6] = 0x83;
        return report;
    }

    public static bool TryParse(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        var data = reply.Length >= 9 && reply[0] == 0x00 ? reply[1..] : reply;
        if (data.Length < 8 || data[0] != 0xA1 || data[5] != 0x83)
            return false;
        charging = data[6] != 0;
        percent = data[7];
        return percent is >= 0 and <= 100;
    }
}

/// <summary>
/// Battery query confirmed on receiver 05AC:024F, collection FF1C:0092.
/// The same collection is used for 05AC:0256 when it is present.
/// Only the battery query is sent.
/// </summary>
public static class TelinkKeyboardBatteryProtocol
{
    public const int ReportLength = 64;
    public const int UsagePage = 0xFF1C;
    public const int UsageId = 0x0092;

    public static bool Matches(int vendorId, int productId) =>
        vendorId == 0x05AC && productId is 0x024F or 0x0256;

    public static byte[] BatteryQuery()
    {
        var report = new byte[ReportLength];
        report[0] = 0x04;
        report[3] = 0x1A;
        report[4] = 0x06;
        report[1] = (byte)(report[3] + report[4]);
        return report;
    }

    public static bool IsQueryEcho(ReadOnlySpan<byte> reply)
    {
        var query = BatteryQuery();
        if (reply.Length < query.Length)
            return false;
        return reply[..query.Length].SequenceEqual(query);
    }

    public static bool TryParse(ReadOnlySpan<byte> reply, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        if (reply.Length < 10)
            return false;
        if (reply[0] != 0x04 || reply[1] != 0x20 || reply[2] != 0x00 || reply[3] != 0x1A || reply[4] != 0x06 || reply[5] != 0x00)
            return false;
        if (reply[8] is < 1 or > 100)
            return false;

        percent = reply[8];
        charging = reply[9] switch
        {
            0 => false,
            2 => true,
            _ => null
        };
        return true;
    }
}

public static class RazerClassicCatalog
{
    // Transaction ids from OpenRazer razermouse_driver.c and razerkbd_driver.c charge_level.
    private static readonly Dictionary<int, byte> TransactionIds = new()
    {
        [0x0059] = 0x3F, [0x005A] = 0x3F,
        [0x0072] = 0x3F, [0x0073] = 0x3F,
        [0x007C] = 0x3F, [0x007D] = 0x3F,
        [0x008F] = 0x1F, [0x0090] = 0x1F,
        [0x0086] = 0x1F, [0x0088] = 0x1F,
        [0x006F] = 0x1F, [0x0070] = 0x1F,
        [0x0062] = 0x1F, [0x0094] = 0x1F, [0x0095] = 0x1F, [0x00E0] = 0x1F,
        [0x0077] = 0x1F, [0x0080] = 0x1F, [0x009A] = 0x1F,
        [0x009C] = 0x1F,
        [0x00A5] = 0x1F, [0x00A6] = 0x1F,
        [0x009E] = 0x1F, [0x009F] = 0x1F,
        [0x00DA] = 0x1F, [0x00DB] = 0x1F,
        [0x00AF] = 0x1F, [0x00B0] = 0x1F,
        [0x00B6] = 0x1F, [0x00B7] = 0x1F, [0x00C2] = 0x1F, [0x00C3] = 0x1F,
        [0x00C4] = 0x1F, [0x00C5] = 0x1F,
        [0x00B3] = 0x1F,
        [0x00AA] = 0x1F, [0x00AB] = 0x1F,
        [0x00CC] = 0x1F, [0x00CD] = 0x1F,
        [0x00D6] = 0x1F, [0x00D7] = 0x1F,
        [0x00A7] = 0x1F, [0x00A8] = 0x1F, [0x00B4] = 0x1F,
        [0x00B8] = 0x1F, [0x00B9] = 0x1F,
        [0x00D3] = 0x1F, [0x00D4] = 0x1F,
        [0x00BE] = 0x1F, [0x00BF] = 0x1F,
        [0x00C0] = 0x1F, [0x00C1] = 0x1F,
        [0x00DE] = 0x1F, [0x00DF] = 0x1F,
        [0x00E5] = 0x1F, [0x00E6] = 0x1F,
        [0x00C7] = 0x1F, [0x00C8] = 0x1F,
        [0x00D0] = 0x1F, [0x00D1] = 0x1F,
        [0x001F] = 0xFF, [0x0024] = 0xFF, [0x0025] = 0xFF, [0x0032] = 0xFF,
        [0x003E] = 0xFF, [0x003F] = 0xFF, [0x0044] = 0xFF, [0x0045] = 0xFF,
        [0x007A] = 0xFF, [0x007B] = 0xFF, [0x0083] = 0xFF,
        [0x0258] = 0x1F, [0x02B9] = 0x1F, [0x02CD] = 0x1F,
        [0x0292] = 0x1F, [0x0298] = 0x1F, [0x02D7] = 0x1F, [0x02D4] = 0x1F,
        [0x025C] = 0x9F, [0x0271] = 0x9F, [0x02BA] = 0x9F,
        [0x0290] = 0x9F, [0x0296] = 0x9F, [0x02D5] = 0x9F, [0x02D2] = 0x9F,
        [0x025A] = 0x3F
    };

    public static bool TryGetTransactionId(int productId, out byte transactionId) =>
        TransactionIds.TryGetValue(productId, out transactionId);

    public static IReadOnlyList<byte> TransactionOrder(int productId)
    {
        var order = new List<byte>();
        if (TryGetTransactionId(productId, out var preferred))
            order.Add(preferred);
        foreach (byte tid in new byte[] { 0x1F, 0x3F, 0xFF, 0x9F, 0x08 })
        {
            if (!order.Contains(tid))
                order.Add(tid);
        }
        return order;
    }

    public static bool IsClassicBatteryPid(int productId) => TransactionIds.ContainsKey(productId);
}
