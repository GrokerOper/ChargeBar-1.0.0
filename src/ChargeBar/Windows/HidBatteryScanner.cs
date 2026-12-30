using System.Runtime.Versioning;
using ChargeBar.Core;
using ChargeBar.Core.Protocols;
using HidSharp;

namespace ChargeBar.Windows;

[SupportedOSPlatform("windows")]
internal static class HidBatteryScanner
{
    private static readonly HashSet<int> BlackSharkPaPids = [0x0555, 0x0556, 0x0557, 0x0583, 0x0A49];
    private static readonly HashSet<int> BlackSharkMediaTekPids = [0x0565, 0x056E, 0x056C, 0x056B, 0x057A, 0x0577, 0x0A55, 0x0A4E];
    private static readonly HashSet<int> BlackShark2020Pids = [0x0528, 0x0527];

    public static List<DeviceObservation> Scan()
    {
        var result = new List<DeviceObservation>();
        List<HidDevice> devices;
        try
        {
            devices = DeviceList.Local.GetHidDevices().ToList();
        }
        catch
        {
            return result;
        }

        var claimed = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var group in devices.GroupBy(GroupKey))
        {
            var list = group.ToList();
            var sample = list[0];
            var name = SafeName(sample);
            DeviceObservation? observation = null;

            try
            {
                if (sample.VendorID == 0x1532)
                    observation = ReadRazer(list, name);
                else if (sample.VendorID == 0x046D)
                    observation = ReadLogitech(list, name);
                else if (sample.VendorID == 0x1D57)
                    observation = ReadArdorReceiver(list, name);
                else if (sample.VendorID == 0x258A)
                    observation = ReadSinoWealth(list, name);
                else
                    observation = ReadSonix(list, name) ?? ReadByKeyboard(list, name);
            }
            catch
            {
                observation = null;
            }

            if (observation is null && IsLikelyWirelessPeripheral(name))
            {
                observation = new DeviceObservation
                {
                    Id = StableId(sample),
                    Name = FriendlyName(sample, name),
                    Kind = DeviceKindClassifier.FromName(name),
                    Transport = "2.4 ГГц / USB",
                    Connected = true,
                    Source = "hid-present",
                    HardwareKey = StableId(sample)
                };
            }

            if (observation is null || !claimed.Add(observation.Id))
                continue;
            result.Add(observation);
        }

        return result;
    }

    private static DeviceObservation? ReadRazer(List<HidDevice> devices, string name)
    {
        var sample = devices[0];
        var pid = sample.ProductID;
        var friendly = FriendlyName(sample, name);

        var blackShark = friendly.Contains("BlackShark", StringComparison.OrdinalIgnoreCase)
                         || name.Contains("BlackShark", StringComparison.OrdinalIgnoreCase);

        if (BlackSharkMediaTekPids.Contains(pid))
        {
            foreach (var vendor in VendorCollections(devices, 0xFF14))
            {
                if (TryMediaTek(vendor, out var percent, out var charging))
                    return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-mediatek");
            }
        }

        if (BlackSharkV3XProtocol.ProductIds.Contains(pid))
        {
            foreach (var vendor in devices.Where(d => SafeFeatureLength(d) >= BlackSharkV3XProtocol.ReportLength && HasUsage(d, 0xFF82)))
            {
                if (TryV3X(vendor, out var percent, out var charging))
                    return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-v3x");
            }
        }

        if (BlackSharkPaPids.Contains(pid) || (blackShark && !BlackSharkV3XProtocol.ProductIds.Contains(pid)))
        {
            foreach (var vendor in VendorCollections(devices, 0xFF00))
            {
                if (TryPa(vendor, out var percent, out var charging))
                    return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-pa");
            }
        }

        if (blackShark && !BlackSharkMediaTekPids.Contains(pid) && !BlackSharkV3XProtocol.ProductIds.Contains(pid))
        {
            foreach (var vendor in VendorCollections(devices, 0xFF14))
            {
                if (TryMediaTek(vendor, out var percent, out var charging))
                    return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-mediatek");
            }
        }

        if (BlackShark2020Pids.Contains(pid))
        {
            var vendor = devices.FirstOrDefault(d => d.GetMaxFeatureReportLength() >= 9);
            if (vendor is not null && Try2020(vendor, out var percent, out var charging))
                return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-2020");
        }

        foreach (var device in devices.Where(d => !BlackSharkV3XProtocol.ProductIds.Contains(pid) && d.GetMaxFeatureReportLength() >= 91))
        {
            if (TryClassic(device, out var percent, out var charging))
            {
                var kind = DeviceKindClassifier.FromName(friendly, DeviceKind.Headset);
                return Obs(sample, friendly, kind, percent, charging, "razer-classic");
            }
        }

        if (friendly.Contains("BlackShark", StringComparison.OrdinalIgnoreCase)
            || name.Contains("Razer", StringComparison.OrdinalIgnoreCase))
        {
            return Obs(sample, friendly, DeviceKindClassifier.FromName(friendly, DeviceKind.Headset), null, null, "razer-present");
        }

        return null;
    }

    private static IEnumerable<HidDevice> VendorCollections(List<HidDevice> devices, int usagePage)
    {
        var matched = devices.Where(d => SafeOutputLength(d) >= 64 && HasUsage(d, usagePage)).ToList();
        if (matched.Count > 0)
            return matched;
        return devices.Where(d => SafeOutputLength(d) >= 64);
    }

    private static int SafeOutputLength(HidDevice device)
    {
        try { return device.GetMaxOutputReportLength(); }
        catch { return 0; }
    }

    private static bool TryPa(HidDevice device, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        using var stream = device.Open();
        stream.ReadTimeout = 80;
        stream.WriteTimeout = 500;
        Drain(stream);
        Write(stream, BlackSharkPaProtocol.RemoteMode(true));
        Thread.Sleep(40);
        try
        {
            if (!QueryPa(stream, 0x21, out percent))
                return false;
            if (QueryPa(stream, 0x2A, out var chargeFlag))
                charging = chargeFlag != 0;
            return true;
        }
        finally
        {
            try { Write(stream, BlackSharkPaProtocol.RemoteMode(false)); }
            catch { /* headset stays usable even if the mode switch is late */ }
        }
    }

    private static bool QueryPa(HidStream stream, byte command, out int value)
    {
        value = 0;
        for (var attempt = 0; attempt < 3; attempt++)
        {
            Write(stream, BlackSharkPaProtocol.RemoteMode(true));
            Thread.Sleep(35);
            Write(stream, BlackSharkPaProtocol.Query(command));
            var until = DateTime.UtcNow.AddMilliseconds(400);
            while (DateTime.UtcNow < until)
            {
                var buf = new byte[Math.Max(64, stream.Device.GetMaxInputReportLength())];
                int read;
                try { read = stream.Read(buf); }
                catch { continue; }
                if (read <= 0)
                    continue;
                if (BlackSharkPaProtocol.TryParseReply(buf.AsSpan(0, read), command, out value))
                    return true;
            }
        }
        return false;
    }

    private static void Drain(HidStream stream)
    {
        var buf = new byte[Math.Max(64, stream.Device.GetMaxInputReportLength())];
        var previous = stream.ReadTimeout;
        stream.ReadTimeout = 20;
        try
        {
            for (var i = 0; i < 12; i++)
            {
                try
                {
                    if (stream.Read(buf) <= 0)
                        break;
                }
                catch
                {
                    break;
                }
            }
        }
        finally
        {
            stream.ReadTimeout = previous;
        }
    }

    private static bool TryMediaTek(HidDevice device, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        using var stream = device.Open();
        stream.ReadTimeout = 350;
        stream.WriteTimeout = 350;
        const byte domain = 0x80;
        Write(stream, BlackSharkMediaTekProtocol.Query(1, 0x21, domain));
        var level = 0;
        if (!ReadUntil(stream, buf => BlackSharkMediaTekProtocol.TryParseReply(buf, 1, 0x21, domain, out level), 6))
            return false;
        percent = level;
        Write(stream, BlackSharkMediaTekProtocol.Query(2, 0x2A, domain));
        var flag = 0;
        if (ReadUntil(stream, buf => BlackSharkMediaTekProtocol.TryParseReply(buf, 2, 0x2A, domain, out flag), 4))
            charging = flag == 1;
        return true;
    }

    private static int SafeFeatureLength(HidDevice device)
    {
        try { return device.GetMaxFeatureReportLength(); }
        catch { return 0; }
    }

    private static bool TryV3X(HidDevice device, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        using var stream = device.Open();
        for (byte transaction = 1; transaction <= 4; transaction++)
        {
            if (!ExchangeV3X(stream, transaction, 0x80, out var batteryReply))
                continue;
            if (!BlackSharkV3XProtocol.TryReadBattery(batteryReply, transaction, out percent))
                continue;

            var chargeTransaction = (byte)(transaction + 4);
            if (ExchangeV3X(stream, chargeTransaction, 0x84, out var chargeReply)
                && BlackSharkV3XProtocol.TryReadCharging(chargeReply, chargeTransaction, out var flag))
                charging = flag;
            return true;
        }
        return false;
    }

    private static bool ExchangeV3X(HidStream stream, byte transaction, byte command, out byte[] reply)
    {
        reply = [];
        var request = BlackSharkV3XProtocol.Query(transaction, command);
        var buffer = new byte[Math.Max(BlackSharkV3XProtocol.ReportLength, stream.Device.GetMaxFeatureReportLength())];
        request.CopyTo(buffer, 0);
        try
        {
            stream.SetFeature(buffer);
        }
        catch
        {
            return false;
        }

        Thread.Sleep(80);
        reply = new byte[buffer.Length];
        reply[0] = BlackSharkV3XProtocol.ReportId;
        try
        {
            stream.GetFeature(reply);
        }
        catch
        {
            return false;
        }

        return reply.Length >= BlackSharkV3XProtocol.ReportLength && reply[0] == BlackSharkV3XProtocol.ReportId;
    }

    private static bool Try2020(HidDevice device, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        using var stream = device.Open();
        var req = new byte[Math.Max(64, device.GetMaxFeatureReportLength())];
        BlackShark2020Protocol.Request.CopyTo(req, 0);
        stream.SetFeature(req);
        Thread.Sleep(80);
        var reply = new byte[req.Length];
        stream.GetFeature(reply);
        if (!BlackShark2020Protocol.TryParse(reply, out percent, out var ch, out var known))
            return false;
        charging = known ? ch : null;
        return true;
    }

    private static bool TryClassic(HidDevice device, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        using var stream = device.Open();
        foreach (byte tid in new byte[] { 0x1F, 0x3F, 0xFF, 0x9F, 0x08 })
        {
            var request = new byte[91];
            RazerClassicProtocol.BuildRequest(tid, 0x07, 0x80).CopyTo(request, 1);
            try
            {
                stream.SetFeature(request);
                Thread.Sleep(60);
                var reply = new byte[91];
                stream.GetFeature(reply);
                if (!RazerClassicProtocol.TryReadBattery(reply, out percent))
                    continue;

                var chargeReq = new byte[91];
                RazerClassicProtocol.BuildRequest(tid, 0x07, 0x84).CopyTo(chargeReq, 1);
                stream.SetFeature(chargeReq);
                Thread.Sleep(60);
                var chargeReply = new byte[91];
                stream.GetFeature(chargeReply);
                if (RazerClassicProtocol.TryReadCharging(chargeReply, out var ch))
                    charging = ch;
                return true;
            }
            catch
            {
                // try next transaction id
            }
        }
        return false;
    }

    private static DeviceObservation? ReadLogitech(List<HidDevice> devices, string name)
    {
        var hidpp = devices.Where(d => HasUsage(d, 0xFF00) && d.GetMaxOutputReportLength() >= 7).ToList();
        if (hidpp.Count == 0)
            return null;

        foreach (var device in hidpp)
        {
            try
            {
                using var stream = device.Open();
                stream.ReadTimeout = 250;
                stream.WriteTimeout = 250;
                for (byte slot = 1; slot <= 6; slot++)
                {
                    if (TryLogitechSlot(stream, slot, out var percent, out var charging))
                    {
                        return Obs(device, string.IsNullOrWhiteSpace(name) ? "Logitech" : name,
                            DeviceKindClassifier.FromName(name), percent, charging, "logitech-hidpp");
                    }
                }
            }
            catch
            {
                // next collection
            }
        }

        return null;
    }

    private static bool TryLogitechSlot(HidStream stream, byte slot, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        foreach (var feature in new ushort[] { 0x1004, 0x1000 })
        {
            Write(stream, Pad(LogitechHidppProtocol.RootFeatureIndex(slot, feature), stream.Device.GetMaxOutputReportLength()));
            byte index = 0;
            if (!ReadUntil(stream, buf => LogitechHidppProtocol.TryReadFeatureIndex(buf, slot, out index), 4) || index == 0)
                continue;

            var fn = feature == 0x1004 ? (byte)1 : (byte)0;
            Write(stream, LogitechHidppProtocol.FeatureRequest(slot, index, fn));
            var level = 0;
            var ch = false;
            var ok = feature == 0x1004
                ? ReadUntil(stream, buf => LogitechHidppProtocol.TryReadUnifiedBattery(buf, out level, out ch), 5)
                : ReadUntil(stream, buf => LogitechHidppProtocol.TryReadBatteryStatus(buf, out level, out ch), 5);
            if (!ok)
                continue;
            percent = level;
            charging = ch;
            return true;
        }
        return false;
    }

    private static readonly Dictionary<string, (int Percent, bool? Charging, DateTime At)> ArdorCache = new(StringComparer.OrdinalIgnoreCase);

    private static DeviceObservation? ReadArdorReceiver(List<HidDevice> devices, string name)
    {
        var collections = devices
            .Where(d => SafeInputLength(d) >= 5)
            .OrderByDescending(d => HasUsage(d, 0x000A))
            .ThenBy(d => SafeInputLength(d))
            .ToList();
        if (collections.Count == 0)
            return null;

        var sample = collections[0];
        var cacheKey = StableId(sample);
        int? confirmed = null;
        bool? charging = null;
        foreach (var battery in collections)
        {
            if (!HasUsage(battery, 0x000A) && SafeInputLength(battery) > 8)
                continue;
            try
            {
                using var stream = battery.Open();
                stream.ReadTimeout = 250;
                var until = DateTime.UtcNow.AddMilliseconds(2800);
                var buf = new byte[Math.Max(8, battery.GetMaxInputReportLength())];
                while (DateTime.UtcNow < until)
                {
                    int read;
                    try { read = stream.Read(buf); }
                    catch { break; }
                    if (read < 5) continue;
                    var pct = ArdorTierProtocol.Decode(buf.AsSpan(0, read), out var flag);
                    if (pct is null) continue;
                    confirmed = pct;
                    charging = flag;
                    sample = battery;
                    break;
                }
            }
            catch
            {
                // receiver busy, try the next collection
            }

            if (confirmed is not null)
                break;
        }

        if (confirmed is int fresh)
        {
            ArdorCache[cacheKey] = (fresh, charging, DateTime.UtcNow);
        }
        else if (ArdorCache.TryGetValue(cacheKey, out var cached) && DateTime.UtcNow - cached.At < TimeSpan.FromSeconds(45))
        {
            confirmed = cached.Percent;
            charging = cached.Charging;
        }

        var label = name.Contains("ARDOR", StringComparison.OrdinalIgnoreCase) || name.Contains("Spirit", StringComparison.OrdinalIgnoreCase)
            ? name
            : "ARDOR 2.4G";
        return Obs(sample, label, DeviceKindClassifier.FromName(label, DeviceKind.Keyboard), confirmed, charging, "ardor-tier");
    }

    private static int SafeInputLength(HidDevice device)
    {
        try { return device.GetMaxInputReportLength(); }
        catch { return 0; }
    }

    private static DeviceObservation? ReadSinoWealth(List<HidDevice> devices, string name)
    {
        foreach (var device in devices.Where(d => d.GetMaxFeatureReportLength() is >= 8 and <= 9 && HasUsage(d, 0xFF00)))
        {
            try
            {
                using var stream = device.Open();
                var size = Math.Max(8, device.GetMaxFeatureReportLength());
                var linkQuery = new byte[size];
                SinoWealthProtocol.LinkQuery().CopyTo(linkQuery, 0);
                stream.SetFeature(linkQuery);
                Thread.Sleep(100);
                var link = new byte[size];
                stream.GetFeature(link);
                if (!SinoWealthProtocol.LinkReady(link))
                    continue;
                var batteryQuery = new byte[size];
                SinoWealthProtocol.BatteryQuery().CopyTo(batteryQuery, 0);
                stream.SetFeature(batteryQuery);
                Thread.Sleep(100);
                var reply = new byte[size];
                stream.GetFeature(reply);
                if (SinoWealthProtocol.TryParseBattery(reply, out var percent, out var charging))
                    return Obs(device, name, DeviceKindClassifier.FromName(name, DeviceKind.Keyboard), percent, charging, "sinowealth");
            }
            catch
            {
                // next
            }
        }

        return ReadByKeyboard(devices, name);
    }

    private static DeviceObservation? ReadSonix(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, 0xFF60) && d.GetMaxOutputReportLength() is 33 or 32);
        if (coll is null)
            return null;
        try
        {
            using var stream = coll.Open();
            stream.ReadTimeout = 500;
            var query = SonixKeyboardProtocol.BatteryQuery();
            if (coll.GetMaxOutputReportLength() == 32)
                query = query[1..];
            stream.Write(Pad(query, coll.GetMaxOutputReportLength()));
            var buf = new byte[Math.Max(33, coll.GetMaxInputReportLength())];
            var n = stream.Read(buf);
            if (SonixKeyboardProtocol.TryParse(buf.AsSpan(0, n), out var percent))
                return Obs(coll, name, DeviceKind.Keyboard, percent, null, "sonix");
        }
        catch
        {
            return null;
        }
        return null;
    }

    private static DeviceObservation? ReadByKeyboard(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, 0xFF02) && d.GetMaxOutputReportLength() >= 20);
        if (coll is null)
            return null;
        try
        {
            using var stream = coll.Open();
            stream.ReadTimeout = 800;
            stream.Write(Pad(ByKeyboardProtocol.Query(0x4A), coll.GetMaxOutputReportLength()));
            var buf = new byte[Math.Max(20, coll.GetMaxInputReportLength())];
            var n = stream.Read(buf);
            if (ByKeyboardProtocol.TryParseBattery(buf.AsSpan(0, Math.Max(n, 20)), out var percent, out var charging))
                return Obs(coll, name, DeviceKind.Keyboard, percent, charging, "by-keyboard");
        }
        catch
        {
            return null;
        }
        return null;
    }

    private static DeviceObservation Obs(HidDevice device, string name, DeviceKind kind, int? percent, bool? charging, string source) => new()
    {
        Id = StableId(device),
        Name = FriendlyName(device, name),
        Kind = kind,
        Transport = "2.4 ГГц / USB",
        Percent = percent,
        Charging = charging,
        Connected = true,
        Source = source,
        HardwareKey = StableId(device)
    };

    private static string GroupKey(HidDevice device)
    {
        // У BlackShark и приёмника ARDOR коллекции одного устройства могут не делить серийный номер.
        if (device.VendorID is 0x1532 or 0x1D57)
            return $"{device.VendorID:X4}:{device.ProductID:X4}";
        return $"{device.VendorID:X4}:{device.ProductID:X4}:{SafeSerial(device)}";
    }

    private static string StableId(HidDevice device)
    {
        var serial = SafeSerial(device);
        return string.IsNullOrWhiteSpace(serial)
            ? $"hid:{device.VendorID:x4}:{device.ProductID:x4}"
            : $"hid:{device.VendorID:x4}:{device.ProductID:x4}:{serial}";
    }

    private static string FriendlyName(HidDevice device, string name)
    {
        if (device.VendorID == 0x1532 && (name.Contains("BlackShark", StringComparison.OrdinalIgnoreCase) || BlackSharkPaPids.Contains(device.ProductID) || BlackSharkMediaTekPids.Contains(device.ProductID) || BlackShark2020Pids.Contains(device.ProductID) || BlackSharkV3XProtocol.ProductIds.Contains(device.ProductID)))
            return string.IsNullOrWhiteSpace(name) ? "Razer BlackShark" : name;
        if (name.Contains("Spirit", StringComparison.OrdinalIgnoreCase) || name.Contains("ARDOR", StringComparison.OrdinalIgnoreCase))
            return name;
        return string.IsNullOrWhiteSpace(name) ? $"HID {device.VendorID:X4}:{device.ProductID:X4}" : name;
    }

    private static bool IsLikelyWirelessPeripheral(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("blackshark") || n.Contains("spirit") || n.Contains("ardor")
               || n.Contains("wireless") || n.Contains("2.4") || n.Contains("bluetooth")
               || n.Contains("receiver");
    }

    private static bool HasUsage(HidDevice device, int usagePage)
    {
        try
        {
            var descriptor = device.GetReportDescriptor();
            foreach (var item in descriptor.DeviceItems)
            {
                foreach (var usage in item.Usages.GetAllValues())
                {
                    if ((usage >> 16) == usagePage)
                        return true;
                }
            }
        }
        catch
        {
            return false;
        }
        return false;
    }

    private static void Write(HidStream stream, byte[] frame)
    {
        var len = Math.Max(frame.Length, stream.Device.GetMaxOutputReportLength());
        stream.Write(Pad(frame, len));
    }

    private static byte[] Pad(byte[] frame, int length)
    {
        if (frame.Length >= length)
            return frame;
        var padded = new byte[length];
        frame.CopyTo(padded, 0);
        return padded;
    }

    private static bool ReadUntil(HidStream stream, Func<byte[], bool> accept, int attempts)
    {
        var buf = new byte[Math.Max(64, stream.Device.GetMaxInputReportLength())];
        for (var i = 0; i < attempts; i++)
        {
            int n;
            try { n = stream.Read(buf); }
            catch { continue; }
            if (n <= 0) continue;
            var slice = buf[..n];
            if (accept(slice))
                return true;
        }
        return false;
    }

    private static bool Assign(bool value, out bool? target)
    {
        target = value;
        return true;
    }

    private static string SafeName(HidDevice device)
    {
        try { return device.GetProductName() ?? ""; }
        catch { return ""; }
    }

    private static string SafeSerial(HidDevice device)
    {
        try { return device.GetSerialNumber() ?? ""; }
        catch { return ""; }
    }
}

internal static class WindowsDeviceScanner
{
    public static IReadOnlyList<DeviceObservation> Scan()
    {
        if (!OperatingSystem.IsWindows())
            return Array.Empty<DeviceObservation>();
        return ScanWindows();
    }

    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    private static List<DeviceObservation> ScanWindows()
    {
        var all = new List<DeviceObservation>();
        try { all.AddRange(BluetoothBatteryScanner.Scan()); } catch { /* keep other sources */ }
        try { all.AddRange(HidBatteryScanner.Scan()); } catch { /* keep other sources */ }

        return all
            .GroupBy(d => d.HardwareKey ?? d.Id, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderByDescending(x => x.Percent.HasValue).First())
            .ToList();
    }
}
