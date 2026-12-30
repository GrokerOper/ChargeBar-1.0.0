namespace ChargeBar.Core.Protocols;

public static class RazerClassicProtocol
{
    public const int ReportLength = 90;

    public static byte[] BuildRequest(byte transactionId, byte commandClass, byte commandId, byte dataSize = 0x02)
    {
        var report = new byte[ReportLength];
        report[1] = transactionId;
        report[5] = dataSize;
        report[6] = commandClass;
        report[7] = commandId;
        byte crc = 0;
        for (var i = 2; i < 88; i++)
            crc ^= report[i];
        report[88] = crc;
        return report;
    }

    public static byte[]? NormalizeReply(ReadOnlySpan<byte> raw)
    {
        if (raw.Length >= ReportLength + 1 && raw[0] == 0x00)
            raw = raw[1..];
        if (raw.Length < ReportLength)
            return null;
        return raw[..ReportLength].ToArray();
    }

    public static bool TryReadBattery(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        var data = NormalizeReply(reply);
        if (data is null || data[0] != 0x02 || data[6] != 0x07 || data[7] != 0x80)
            return false;
        percent = (int)Math.Round(data[9] / 255.0 * 100.0);
        return percent is >= 0 and <= 100;
    }

    public static bool TryReadCharging(ReadOnlySpan<byte> reply, out bool charging)
    {
        charging = false;
        var data = NormalizeReply(reply);
        if (data is null || data[0] != 0x02 || data[6] != 0x07 || data[7] != 0x84)
            return false;
        charging = data[9] != 0;
        return true;
    }
}

public static class BlackSharkPaProtocol
{
    public static byte[] RemoteMode(bool on)
    {
        var frame = new byte[64];
        frame[0] = 0x02;
        frame[1] = 0x80;
        frame[2] = 0x07;
        frame[5] = (byte)'P';
        frame[6] = (byte)'A';
        frame[7] = 0x0E;
        frame[9] = 0x02;
        frame[10] = 0xE1;
        frame[11] = on ? (byte)0x01 : (byte)0x00;
        return frame;
    }

    public static byte[] Query(byte command)
    {
        var frame = new byte[64];
        frame[0] = 0x02;
        frame[1] = 0x80;
        frame[2] = 0x08;
        frame[5] = (byte)'P';
        frame[6] = (byte)'A';
        frame[7] = 0x08;
        frame[9] = 0x03;
        frame[10] = command;
        return frame;
    }

    public static bool TryParseReply(ReadOnlySpan<byte> raw, byte command, out int value)
    {
        value = 0;
        var data = raw;
        if (data.Length >= 16 && data[0] != 0x02 && data[1] == 0x0E)
        {
            // some stacks omit nothing; keep as is
        }

        if (data.Length < 16)
            return false;

        var offset = data[0] == 0x02 ? 0 : -1;
        if (offset < 0)
        {
            if (data.Length < 15 || data[0] != 0x0E)
                return false;
            // treat missing report id by shifting virtually
            if (data[1] != (byte)'P' || data[2] != (byte)'I')
                return false;
            if (data[11] != command || data[12] != 0x01)
                return false;
            value = data[14];
            return command != 0x21 || value is >= 0 and <= 100;
        }

        if (data[2] != 0x0E && !(data[1] == 0x0E || data[2] == (byte)'P'))
        {
            // accept canonical header 02 0E 50 49
        }

        var hasPi = (data.Length > 3 && data[2] == (byte)'P' && data[3] == (byte)'I')
                    || (data.Length > 4 && data[1] == 0x0E && data[2] == (byte)'P' && data[3] == (byte)'I');
        if (!hasPi && !(data[1] == 0x0E))
            return false;

        var cmdIndex = data[0] == 0x02 && data[1] == 0x0E ? 12 : 12;
        if (data.Length <= cmdIndex + 3)
            return false;
        if (data[cmdIndex] != command || data[cmdIndex + 1] != 0x01)
            return false;
        value = data[cmdIndex + 3];
        if (command == 0x21)
            return value is >= 0 and <= 100;
        return true;
    }
}

public static class BlackSharkMediaTekProtocol
{
    public static byte[] Query(byte sequence, byte command, byte domain)
    {
        var frame = new byte[64];
        frame[0] = 0x02;
        frame[2] = (byte)(0x60 | (sequence & 0x1F));
        frame[6] = 0x04;
        frame[9] = domain;
        frame[10] = command;
        byte xor = 0;
        for (var i = 0; i < 62; i++)
            xor ^= frame[i];
        frame[62] = xor;
        return frame;
    }

    public static bool TryParseReply(ReadOnlySpan<byte> raw, byte sequence, byte command, byte domain, out int value)
    {
        value = 0;
        if (raw.Length < 14 || raw[0] != 0x02)
            return false;
        if ((raw[2] & 0x1F) != (sequence & 0x1F))
            return false;
        if (raw[9] != domain || raw[10] != command || raw[11] != 0x01)
            return false;
        if (raw[12] == 0)
            return false;
        byte xor = 0;
        var limit = Math.Min(62, raw.Length);
        for (var i = 0; i < limit; i++)
            xor ^= raw[i];
        if (raw.Length > 62 && raw[62] != xor)
            return false;
        value = raw[13];
        if (command == 0x21)
            return value is >= 1 and <= 100;
        return value is 0 or 1;
    }
}

public static class BlackSharkV3XProtocol
{
    public const int ReportLength = 64;
    public const byte ReportId = 0x07;

    public static readonly HashSet<int> ProductIds = [0x057C, 0x057D, 0x0A5B, 0x1021, 0x1022];

    public static byte[] Query(byte transactionId, byte command)
    {
        var report = new byte[ReportLength];
        report[0] = ReportId;
        report[2] = transactionId;
        report[6] = 0x02;
        report[7] = 0x07;
        report[8] = command;
        report[9] = 0x00;
        report[10] = 0x00;
        report[62] = Checksum(report);
        return report;
    }

    public static byte Checksum(ReadOnlySpan<byte> report)
    {
        byte crc = 0;
        var end = Math.Min(report.Length, 61);
        for (var i = 3; i < end; i++)
            crc ^= report[i];
        return crc;
    }

    public static bool TryReadBattery(ReadOnlySpan<byte> reply, byte transactionId, out int percent)
    {
        percent = 0;
        if (!TryReadValue(reply, transactionId, 0x80, out var value) || value > 100)
            return false;
        percent = value;
        return true;
    }

    public static bool TryReadCharging(ReadOnlySpan<byte> reply, byte transactionId, out bool charging)
    {
        charging = false;
        if (!TryReadValue(reply, transactionId, 0x84, out var value) || value > 1)
            return false;
        charging = value != 0;
        return true;
    }

    private static bool TryReadValue(ReadOnlySpan<byte> reply, byte transactionId, byte command, out int value)
    {
        value = 0;
        if (reply.Length < ReportLength || reply[0] != ReportId)
            return false;
        if (reply[2] != transactionId || reply[7] != 0x07 || reply[8] != command)
            return false;
        if (reply[62] != Checksum(reply))
            return false;
        if (reply[1] is 0x03 or 0x04 or 0x05)
            return false;
        if (reply[6] < 2)
            return false;
        value = reply[10];
        return true;
    }
}

public static class BlackShark2020Protocol
{
    public static readonly byte[] Request =
    [
        0xFF, 0x0A, 0x00, 0xFD, 0x04, 0x12, 0xF1, 0x02, 0x05
    ];

    public static bool TryParse(ReadOnlySpan<byte> reply, out int percent, out bool charging, out bool chargingKnown)
    {
        percent = 0;
        charging = false;
        chargingKnown = false;
        if (reply.Length < 8)
            return false;

        var data = reply[0] == 0xFF ? reply : reply;
        // Observed layouts vary; look for a level byte in 10..100 and a known state nibble.
        for (var i = 1; i < Math.Min(data.Length, 16); i++)
        {
            if (data[i] is 0x01 or 0x02 or 0x03 or 0x06 or 0x09)
            {
                chargingKnown = true;
                charging = data[i] is 0x09 or 0x06;
                for (var j = 1; j < Math.Min(data.Length, 16); j++)
                {
                    if (data[j] is >= 10 and <= 100 && data[j] != data[i])
                    {
                        percent = data[j];
                        return true;
                    }
                }
            }
        }

        return false;
    }
}

public static class ArdorTierProtocol
{
    public static int? Decode(ReadOnlySpan<byte> report) => Decode(report, out _);

    public static int? Decode(ReadOnlySpan<byte> report, out bool? charging)
    {
        charging = null;
        if (report.Length >= 6 && report[0] != 0x03 && report[1] == 0x03)
            report = report[1..];
        if (report.Length < 5 || report[0] != 0x03)
            return null;

        // ARDOR Fury и похожие приёмники: 03 00 40, заряд четвертями в старшем полубайте.
        if (report[1] == 0x00)
        {
            return (report[3] >> 4) switch
            {
                0x1 => 25,
                0x3 => 50,
                0x7 => 75,
                0xF => 100,
                _ => null
            };
        }

        // Обычный приёмник Xenta/ARDOR: 03 <модель> 40 <состояние> <процент>.
        if (report[2] is not (0x40 or 0x41 or 0x43))
            return null;
        var percent = report[4];
        if (percent is < 1 or > 100)
            return null;
        if (report[3] <= 0x0F)
            charging = report[3] == 0x03 || (report[3] & 0x02) != 0;
        return percent;
    }
}

public static class SonixKeyboardProtocol
{
    public static byte[] BatteryQuery()
    {
        var report = new byte[33];
        report[0] = 0x20;
        report[1] = 0x01;
        var sum = 0;
        for (var i = 0; i < 32; i++)
            sum += report[i];
        report[32] = (byte)(sum & 0xFF);
        return report;
    }

    public static bool TryParse(ReadOnlySpan<byte> reply, out int percent)
    {
        percent = 0;
        if (reply.Length < 4)
            return false;
        var data = reply[0] == 0x20 ? reply : reply;
        if (data[0] != 0x20 || data[1] != 0x01)
            return false;
        percent = data[3];
        return percent is >= 1 and <= 100;
    }
}

public static class SinoWealthProtocol
{
    public static byte[] LinkQuery() => [0x05, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
    public static byte[] BatteryQuery() => [0x05, 0x90, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];

    public static bool LinkReady(ReadOnlySpan<byte> reply)
    {
        var data = Normalize(reply);
        return data.Length >= 3 && data[0] == 0x05 && data[1] == 0x80 && data[2] == 0x01;
    }

    private static ReadOnlySpan<byte> Normalize(ReadOnlySpan<byte> reply) =>
        reply.Length >= 9 && reply[0] != 0x05 && reply[1] == 0x05 ? reply[1..] : reply;

    public static bool TryParseBattery(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        reply = Normalize(reply);
        if (reply.Length < 4 || reply[0] != 0x05 || reply[1] != 0x90)
            return false;
        if (reply[2] == 0x10)
        {
            charging = reply[3] is 0x01 or 0x02;
            return false;
        }
        if (reply[2] != 0x11)
            return false;
        percent = reply[3];
        return percent is >= 0 and <= 100;
    }
}

public static class LogitechHidppProtocol
{
    public static byte[] RootFeatureIndex(byte deviceIndex, ushort featureId, byte softwareId = 0x0A)
    {
        var packet = new byte[7];
        packet[0] = 0x10;
        packet[1] = deviceIndex;
        packet[2] = 0x00;
        packet[3] = (byte)(0x00 | softwareId);
        packet[4] = (byte)(featureId >> 8);
        packet[5] = (byte)(featureId & 0xFF);
        return packet;
    }

    public static byte[] FeatureRequest(byte deviceIndex, byte featureIndex, byte function, byte softwareId = 0x0A)
    {
        var packet = new byte[20];
        packet[0] = 0x11;
        packet[1] = deviceIndex;
        packet[2] = featureIndex;
        packet[3] = (byte)((function << 4) | (softwareId & 0x0F));
        return packet;
    }

    public static bool TryReadFeatureIndex(ReadOnlySpan<byte> reply, byte deviceIndex, out byte index)
    {
        index = 0;
        if (reply.Length >= 5 && reply[1] == deviceIndex && reply[2] == 0x00)
        {
            index = reply[4];
            return index != 0;
        }

        // Some stacks deliver the HID++ payload without repeating the report id.
        if (reply.Length >= 4 && reply[0] == deviceIndex && reply[1] == 0x00)
        {
            index = reply[3];
            return index != 0;
        }

        return false;
    }

    public static bool TryReadUnifiedBattery(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (reply.Length < 7)
            return false;
        percent = reply[4];
        if (percent is < 1 or > 100)
            return false;
        charging = reply[6] is 1 or 2 or 3 or 4;
        return true;
    }

    public static bool TryReadBatteryStatus(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (reply.Length < 7)
            return false;
        percent = reply[4];
        var status = reply[6];
        if (status is 5 or 6)
            return false;
        if (percent == 0)
        {
            percent = status switch
            {
                1 or 2 => 50,
                3 => 90,
                4 => 20,
                _ => 0
            };
        }
        charging = status is 1 or 2 or 3 or 4;
        return percent is >= 1 and <= 100;
    }
}

public static class ByKeyboardProtocol
{
    public static byte[] Query(byte command)
    {
        var report = new byte[20];
        report[0] = 0x13;
        report[1] = command;
        report[2] = 0x01;
        var sum = 0;
        for (var i = 0; i < 19; i++)
            sum += report[i];
        report[19] = (byte)(sum & 0xFF);
        return report;
    }

    public static bool TryParseBattery(ReadOnlySpan<byte> reply, out int percent, out bool charging)
    {
        percent = 0;
        charging = false;
        if (reply.Length < 20 || reply[0] != 0x13 || (reply[1] & 0x7F) != 0x4A)
            return false;
        var sum = 0;
        for (var i = 0; i < 19; i++)
            sum += reply[i];
        if ((byte)(sum & 0xFF) != reply[19])
            return false;
        percent = reply[5];
        charging = (reply[6] & 0xF0) == 0x10;
        return percent is >= 1 and <= 100;
    }
}
