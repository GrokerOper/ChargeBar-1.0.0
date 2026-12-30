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
                observation = ReadStandardBattery(list, name);
                if (sample.VendorID == 0x1532)
                    observation = Prefer(ReadRazer(list, name), observation);
                else if (sample.VendorID == 0x046D)
                    observation = Prefer(ReadLogitech(list, name), observation);
                else if (sample.VendorID == 0x1D57)
                    observation = Prefer(ReadArdorReceiver(list, name), observation);
                else if (sample.VendorID == 0x258A)
                    observation = Prefer(ReadGlorious(list, name) ?? ReadSinoWealth(list, name), observation);
                else if (sample.VendorID == 0x1038)
                    observation = Prefer(ReadSteelSeries(list, name), observation);
                else if (sample.VendorID is 0x03F0 or 0x0951)
                    observation = Prefer(ReadHyperX(list, name), observation);
                else if (sample.VendorID == 0x1B1C)
                    observation = Prefer(ReadCorsair(list, name), observation);
                else if (sample.VendorID == 0x054C)
                    observation = Prefer(ReadPlayStation(list, name) ?? ReadSonyWireless(list, name), observation);
                else if (TelinkKeyboardBatteryProtocol.Matches(sample.VendorID, sample.ProductID))
                    observation = Prefer(ReadTelinkKeyboard(list, name), observation);
                else if (EightBitDoBatteryProtocol.Matches(sample.VendorID, sample.ProductID))
                    observation = Prefer(ReadEightBitDo(list, name), observation);
                else if (NintendoSwitchBatteryProtocol.Matches(sample.VendorID, sample.ProductID))
                    observation = Prefer(PresentRecognized(list, sample, name), observation);
                else if (!WirelessPresence.IsKnownUndocumented(sample.VendorID, sample.ProductID)
                         && sample.VendorID != 0x2EA8)
                    observation = Prefer(ReadCompx(list, name) ?? ReadSonix(list, name) ?? ReadByKeyboard(list, name), observation);
            }
            catch
            {
                observation = null;
            }

            observation ??= PresentWireless(list, sample, name);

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
        foreach (var tid in RazerClassicCatalog.TransactionOrder(device.ProductID))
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
        var hidpp = devices.Where(d => (HasUsage(d, 0xFF00) || HasUsage(d, 0xFF43)) && SafeOutputLength(d) >= 7).ToList();
        if (hidpp.Count == 0)
            return null;

        foreach (var device in hidpp)
        {
            try
            {
                using var stream = device.Open();
                stream.ReadTimeout = 250;
                stream.WriteTimeout = 250;
                foreach (var slot in LogitechSlots)
                {
                    if (TryLogitechSlot(stream, slot, out var percent, out var charging))
                    {
                        return Obs(device, string.IsNullOrWhiteSpace(name) ? "Logitech" : name,
                            DeviceKindClassifier.FromHardware(device.VendorID, device.ProductID, name), percent, charging, "logitech-hidpp");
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

    private static readonly byte[] LogitechSlots = [0xFF, 1, 2, 3, 4, 5, 6];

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
        if (device.VendorID is 0x1532 or 0x1D57 or 0x05AC or 0x2EA8 or 0x1038 or 0x03F0 or 0x0951 or 0x1B1C or 0x054C or 0x046D or 0x258A or 0x2DC8 or 0x057E)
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
        return WirelessPresence.PresentName(device.VendorID, device.ProductID, name);
    }

    private static DeviceObservation? Prefer(DeviceObservation? preferred, DeviceObservation? fallback)
    {
        if (preferred?.Percent is not null)
            return preferred;
        if (fallback?.Percent is not null)
            return fallback;
        return preferred ?? fallback;
    }

    private static DeviceObservation? PresentWireless(List<HidDevice> devices, HidDevice sample, string name)
    {
        var usages = CollectUsages(devices);
        var kind = DeviceKindClassifier.FromHardware(sample.VendorID, sample.ProductID, name, usages);
        var keyboardAndMouse = usages.Any(u => u == 0x00010006) && usages.Any(u => u == 0x00010002);
        var battery = devices.Any(d => HasBatteryStrength(d));
        if (!WirelessPresence.ShouldShow(sample.VendorID, sample.ProductID, name, kind, battery, keyboardAndMouse)
            && !IsLikelyWirelessPeripheral(name))
            return null;
        if (kind == DeviceKind.Generic
            && !WirelessPresence.IsKnownUndocumented(sample.VendorID, sample.ProductID)
            && !GamingDeviceCatalog.IsRecognized(sample.VendorID, sample.ProductID))
            return null;

        return new DeviceObservation
        {
            Id = StableId(sample),
            Name = FriendlyName(sample, name),
            Kind = kind == DeviceKind.Generic ? DeviceKindClassifier.FromName(name) : kind,
            Transport = "2.4 ГГц / USB",
            Connected = true,
            Source = "hid-present",
            HardwareKey = StableId(sample)
        };
    }

    private static bool IsLikelyWirelessPeripheral(string name) => WirelessPresence.LooksWireless(name);

    private static DeviceObservation? ReadStandardBattery(List<HidDevice> devices, string name)
    {
        foreach (var device in devices)
        {
            try
            {
                var descriptor = device.GetRawReportDescriptor();
                if (!HidBatteryStrength.TryFindFeature(descriptor, out var field))
                    continue;
                var length = SafeFeatureLength(device);
                if (length <= 0)
                    continue;
                using var stream = device.Open();
                var buffer = new byte[length];
                buffer[0] = field.ReportId;
                stream.GetFeature(buffer);
                if (!HidBatteryStrength.TryReadPercent(buffer, field, out var percent))
                    continue;
                var kind = DeviceKindClassifier.FromHardware(device.VendorID, device.ProductID, name, CollectUsages(devices));
                return Obs(device, name, kind, percent, null, "hid-battery-strength");
            }
            catch
            {
                // next collection
            }
        }

        return null;
    }

    private static DeviceObservation? ReadSteelSeries(List<HidDevice> devices, string name)
    {
        var pid = devices[0].ProductID;
        if (!SteelSeriesBatteryProtocol.IsKnown(pid))
            return null;

        foreach (var device in devices.Where(d => SafeOutputLength(d) >= 2 || SafeFeatureLength(d) >= 2))
        {
            try
            {
                using var stream = device.Open();
                stream.ReadTimeout = 400;
                stream.WriteTimeout = 400;
                if (SteelSeriesBatteryProtocol.Arctis7Pids.Contains(pid) && HasUsage(device, 0xFF43))
                {
                    Write(stream, SteelSeriesBatteryProtocol.Arctis7Query());
                    if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseArctis7(buf, out _), out var reply)
                        && SteelSeriesBatteryProtocol.TryParseArctis7(reply, out var percent))
                        return Obs(device, name, DeviceKind.Headset, percent, null, "steelseries-arctis7");
                }
                else if (SteelSeriesBatteryProtocol.Arctis1Pids.Contains(pid))
                {
                    Write(stream, SteelSeriesBatteryProtocol.Arctis1Query());
                    if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseArctis1(buf, out _), out var reply)
                        && SteelSeriesBatteryProtocol.TryParseArctis1(reply, out var percent))
                        return Obs(device, name, DeviceKind.Headset, percent, null, "steelseries-arctis1");
                }
                else if (SteelSeriesBatteryProtocol.Arctis9Pids.Contains(pid))
                {
                    Write(stream, SteelSeriesBatteryProtocol.Arctis9Query());
                    if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseArctis9(buf, out _, out _), out var reply)
                        && SteelSeriesBatteryProtocol.TryParseArctis9(reply, out var percent, out var charging))
                        return Obs(device, name, DeviceKind.Headset, percent, charging, "steelseries-arctis9");
                }
                else if ((SteelSeriesBatteryProtocol.Nova5Pids.Contains(pid) || SteelSeriesBatteryProtocol.Nova7DiscretePids.Contains(pid) || SteelSeriesBatteryProtocol.Nova7PercentPids.Contains(pid) || SteelSeriesBatteryProtocol.Arctis7PlusPids.Contains(pid) || SteelSeriesBatteryProtocol.GameBudsPids.Contains(pid))
                         && (HasUsage(device, 0xFFC0) || devices.All(d => !HasUsage(d, 0xFFC0))))
                {
                    Write(stream, SteelSeriesBatteryProtocol.NovaQuery());
                    if (SteelSeriesBatteryProtocol.Nova5Pids.Contains(pid))
                    {
                        if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseNova5(buf, out _, out _), out var reply)
                            && SteelSeriesBatteryProtocol.TryParseNova5(reply, out var percent, out var charging))
                            return Obs(device, name, DeviceKind.Headset, percent, charging, "steelseries-nova5");
                    }
                    else if (SteelSeriesBatteryProtocol.Arctis7PlusPids.Contains(pid))
                    {
                        if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseArctis7Plus(buf, out _, out _), out var reply)
                            && SteelSeriesBatteryProtocol.TryParseArctis7Plus(reply, out var percent, out var charging))
                            return Obs(device, name, DeviceKind.Headset, percent, charging, "steelseries-arctis7-plus");
                    }
                    else if (SteelSeriesBatteryProtocol.GameBudsPids.Contains(pid))
                    {
                        if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseGameBuds(buf, out _), out var reply)
                            && SteelSeriesBatteryProtocol.TryParseGameBuds(reply, out var percent))
                            return Obs(device, name, DeviceKind.Headset, percent, null, "steelseries-gamebuds");
                    }
                    else if (ReadMatch(stream, buf => SteelSeriesBatteryProtocol.TryParseNova7(buf, pid, out _, out _), out var reply)
                             && SteelSeriesBatteryProtocol.TryParseNova7(reply, pid, out var percent, out var charging))
                    {
                        return Obs(device, name, DeviceKind.Headset, percent, charging, "steelseries-nova7");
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

    private static DeviceObservation? ReadHyperX(List<HidDevice> devices, string name)
    {
        var sample = devices[0];
        var pid = sample.ProductID;
        var vid = sample.VendorID;
        try
        {
            if (vid == 0x03F0 && pid == 0x098D)
                return QueryHyperX(devices, name, 0xFF43, HyperXBatteryProtocol.CloudAlphaQuery(0x03), HyperXBatteryProtocol.CloudAlphaQuery(0x0B), HyperXBatteryProtocol.CloudAlphaQuery(0x0C), "hyperx-alpha",
                    (ReadOnlySpan<byte> reply, byte cmd, out int value) => HyperXBatteryProtocol.TryParseCloudAlpha(reply, cmd, out value));
            if (vid == 0x03F0 && pid is 0x0696 or 0x018B)
                return ReadHyperXCloudIi(devices, name);
            if (vid == 0x0951 && pid == 0x1718)
                return ReadKingstonCloudIi(devices, name);
            if (vid == 0x03F0 && pid is 0x05B7 or 0x0C9D or 0x0FCC or 0x0995 or 0x0795)
                return ReadHyperXCloudIii(devices, name);
            if (vid == 0x03F0 && pid is 0x02CC or 0x06BE)
                return ReadHyperXCloudIiiS(devices, name);
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static DeviceObservation? QueryHyperX(
        List<HidDevice> devices, string name, int usagePage, byte[] link, byte[] battery, byte[] charge, string source,
        TryHyperX parse)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, usagePage) && SafeOutputLength(d) >= battery.Length)
                   ?? devices.FirstOrDefault(d => SafeOutputLength(d) >= battery.Length);
        if (coll is null)
            return null;
        using var stream = coll.Open();
        stream.ReadTimeout = 800;
        Write(stream, link);
        if (!ReadMatch(stream, buf => parse(buf, link[2], out _), out var linkReply)
            || !parse(linkReply, link[2], out var linkValue)
            || linkValue == 0x01)
            return null;
        Write(stream, battery);
        if (!ReadMatch(stream, buf => parse(buf, battery[2], out _), out var levelReply) || !parse(levelReply, battery[2], out var percent))
            return null;
        bool? charging = null;
        Write(stream, charge);
        if (ReadMatch(stream, buf => parse(buf, charge[2], out _), out var chargeReply) && parse(chargeReply, charge[2], out var flag))
            charging = flag != 0;
        return Obs(coll, name, DeviceKind.Headset, percent, charging, source);
    }

    private delegate bool TryHyperX(ReadOnlySpan<byte> reply, byte command, out int value);

    private static DeviceObservation? ReadHyperXCloudIi(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsagePair(d, 0xFF90, 0x0303) && SafeOutputLength(d) >= 52)
                   ?? devices.FirstOrDefault(d => SafeOutputLength(d) >= 52);
        if (coll is null)
            return null;
        using var stream = coll.Open();
        stream.ReadTimeout = 1000;
        Write(stream, HyperXBatteryProtocol.CloudIiQuery(0x02));
        if (!ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseCloudIiLevel(buf, out _), out var levelReply)
            || !HyperXBatteryProtocol.TryParseCloudIiLevel(levelReply, out var percent))
            return null;
        bool? charging = null;
        Write(stream, HyperXBatteryProtocol.CloudIiQuery(0x03));
        if (ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseCloudIiCharging(buf, out _), out var chargeReply)
            && HyperXBatteryProtocol.TryParseCloudIiCharging(chargeReply, out var flag))
            charging = flag;
        return Obs(coll, name, DeviceKind.Headset, percent, charging, "hyperx-cloud-ii");
    }

    private static DeviceObservation? ReadKingstonCloudIi(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, 0xFF13) && SafeOutputLength(d) >= 62);
        if (coll is null)
            return null;
        using var stream = coll.Open();
        stream.ReadTimeout = 1000;
        try { stream.Read(new byte[Math.Max(20, coll.GetMaxInputReportLength())]); } catch { /* prepare read used by the published exchange */ }
        Write(stream, HyperXBatteryProtocol.KingstonCloudIiQuery(0x02));
        if (!ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseKingstonCloudIi(buf, 0x02, out _), out var levelReply)
            || !HyperXBatteryProtocol.TryParseKingstonCloudIi(levelReply, 0x02, out var percent))
            return null;
        bool? charging = null;
        Write(stream, HyperXBatteryProtocol.KingstonCloudIiQuery(0x03));
        if (ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseKingstonCloudIi(buf, 0x03, out _), out var chargeReply)
            && HyperXBatteryProtocol.TryParseKingstonCloudIi(chargeReply, 0x03, out var flag))
            charging = flag != 0;
        return Obs(coll, name, DeviceKind.Headset, percent, charging, "hyperx-cloud-ii-kingston");
    }

    private static DeviceObservation? ReadHyperXCloudIii(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, 0xFF13) && SafeOutputLength(d) >= 62)
                   ?? devices.FirstOrDefault(d => SafeOutputLength(d) >= 62);
        if (coll is null)
            return null;
        using var stream = coll.Open();
        stream.ReadTimeout = 800;
        var battery = HyperXBatteryProtocol.CloudIiiQuery(0x89);
        try { Write(stream, battery); }
        catch
        {
            var feature = Pad(battery, Math.Max(battery.Length, SafeFeatureLength(coll)));
            stream.SetFeature(feature);
        }
        if (!ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseCloudIiiLevel(buf, out _), out var levelReply)
            || !HyperXBatteryProtocol.TryParseCloudIiiLevel(levelReply, out var percent))
            return null;
        bool? charging = null;
        try { Write(stream, HyperXBatteryProtocol.CloudIiiQuery(0x8A)); } catch { /* charging is optional */ }
        if (ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseCloudIiiCharging(buf, out _), out var chargeReply)
            && HyperXBatteryProtocol.TryParseCloudIiiCharging(chargeReply, out var flag))
            charging = flag;
        return Obs(coll, name, DeviceKind.Headset, percent, charging, "hyperx-cloud-iii");
    }

    private static DeviceObservation? ReadHyperXCloudIiiS(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => SafeOutputLength(d) >= 64);
        if (coll is null)
            return null;
        using var stream = coll.Open();
        stream.ReadTimeout = 800;
        Write(stream, HyperXBatteryProtocol.CloudIiiSQuery(0x06));
        if (!ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseCloudIiiS(buf, 0x06, out _), out var levelReply)
            || !HyperXBatteryProtocol.TryParseCloudIiiS(levelReply, 0x06, out var percent))
            return null;
        bool? charging = null;
        Write(stream, HyperXBatteryProtocol.CloudIiiSQuery(0x48));
        if (ReadMatch(stream, buf => HyperXBatteryProtocol.TryParseCloudIiiS(buf, 0x48, out _), out var chargeReply)
            && HyperXBatteryProtocol.TryParseCloudIiiS(chargeReply, 0x48, out var flag))
            charging = flag == 1;
        return Obs(coll, name, DeviceKind.Headset, percent, charging, "hyperx-cloud-iii-s");
    }

    private static DeviceObservation? ReadCorsair(List<HidDevice> devices, string name)
    {
        var pid = devices[0].ProductID;
        if (CorsairBatteryProtocol.VoidPids.Contains(pid))
        {
            var coll = devices.FirstOrDefault(d => HasUsagePair(d, 0xFFC5, 0x0001))
                       ?? devices.FirstOrDefault(d => SafeOutputLength(d) >= 2);
            if (coll is null)
                return null;
            try
            {
                using var stream = coll.Open();
                stream.ReadTimeout = 800;
                Write(stream, CorsairBatteryProtocol.VoidQuery());
                if (ReadMatch(stream, buf => CorsairBatteryProtocol.TryParseVoid(buf, out _, out _), out var reply)
                    && CorsairBatteryProtocol.TryParseVoid(reply, out var percent, out var charging))
                    return Obs(coll, name, DeviceKind.Headset, percent, charging, "corsair-void");
            }
            catch
            {
                return null;
            }
        }

        if (CorsairBatteryProtocol.Hs80Pids.Contains(pid) || CorsairBatteryProtocol.VirtuosoPids.Contains(pid))
        {
            var hinted = CorsairBatteryProtocol.Hs80Pids.Contains(pid)
                ? (pid == 0x0A69 ? (byte)0x08 : (byte)0x09)
                : CorsairBatteryProtocol.VirtuosoTarget(pid);
            var alternate = hinted == 0x08 ? (byte)0x09 : (byte)0x08;
            var coll = devices.FirstOrDefault(d => HasUsage(d, 0xFF42) && SafeOutputLength(d) >= 64);
            if (coll is null)
                return null;
            try
            {
                using var stream = coll.Open();
                stream.ReadTimeout = 800;
                foreach (var target in new[] { hinted, alternate })
                {
                    Write(stream, CorsairBatteryProtocol.Hs80Query(target));
                    if (ReadMatch(stream, buf => CorsairBatteryProtocol.TryParseHs80(buf, target, out _), out var reply)
                        && CorsairBatteryProtocol.TryParseHs80(reply, target, out var percent))
                    {
                        var source = CorsairBatteryProtocol.VirtuosoPids.Contains(pid) ? "corsair-virtuoso" : "corsair-hs80";
                        return Obs(coll, name, DeviceKind.Headset, percent, null, source);
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        return null;
    }

    private static DeviceObservation? ReadPlayStation(List<HidDevice> devices, string name)
    {
        var pid = devices[0].ProductID;
        if (!PlayStationBatteryProtocol.DualSensePids.Contains(pid) && !PlayStationBatteryProtocol.DualShock4Pids.Contains(pid))
            return null;
        foreach (var device in devices.Where(d => SafeInputLength(d) >= 64))
        {
            try
            {
                using var stream = device.Open();
                stream.ReadTimeout = 250;
                var until = DateTime.UtcNow.AddMilliseconds(700);
                var buf = new byte[Math.Max(78, device.GetMaxInputReportLength())];
                while (DateTime.UtcNow < until)
                {
                    int read;
                    try { read = stream.Read(buf); }
                    catch { break; }
                    if (read <= 0)
                        continue;
                    if (PlayStationBatteryProtocol.TryParse(buf.AsSpan(0, read), pid, out var percent, out var charging))
                        return Obs(device, name, DeviceKind.Gamepad, percent, charging, "playstation-hid");
                }
            }
            catch
            {
                // next collection
            }
        }

        return null;
    }

    private static readonly Dictionary<string, (int? Percent, bool Charging, DateTime At)> PulseCache = new(StringComparer.OrdinalIgnoreCase);

    private static DeviceObservation? ReadSonyWireless(List<HidDevice> devices, string name)
    {
        var sample = devices[0];
        if (SonyPulse3dProtocol.Matches(sample.VendorID, sample.ProductID))
            return ReadPulse3d(devices, name);
        if (SonyInzoneProtocol.Matches(sample.VendorID, sample.ProductID))
            return ReadInzone(devices, name);
        if (SonyInzoneBudsProtocol.Matches(sample.VendorID, sample.ProductID))
            return ReadInzoneBuds(devices, name);
        return null;
    }

    private static DeviceObservation? ReadPulse3d(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsagePair(d, SonyPulse3dProtocol.UsagePage, SonyPulse3dProtocol.UsageId) && SafeInputLength(d) >= 8)
                   ?? devices.FirstOrDefault(d => SafeInputLength(d) >= 8);
        if (coll is null)
            return PresentRecognized(devices, devices[0], name);

        var cacheKey = StableId(coll);
        int? percent = null;
        bool? charging = null;
        try
        {
            using var stream = coll.Open();
            stream.ReadTimeout = 200;
            var until = DateTime.UtcNow.AddMilliseconds(700);
            var buf = new byte[Math.Max(8, coll.GetMaxInputReportLength())];
            while (DateTime.UtcNow < until)
            {
                int read;
                try { read = stream.Read(buf); }
                catch { break; }
                if (read < 8)
                    continue;
                if (!SonyPulse3dProtocol.TryParse(buf.AsSpan(0, read), out var parsed, out var flag, out var connected))
                    continue;
                if (!connected)
                {
                    percent = null;
                    charging = null;
                    PulseCache.Remove(cacheKey);
                    break;
                }

                percent = parsed;
                charging = flag;
                PulseCache[cacheKey] = (parsed, flag, DateTime.UtcNow);
                break;
            }
        }
        catch
        {
            // keep the last status report if the dongle is busy
        }

        if (percent is null && charging is not true
            && PulseCache.TryGetValue(cacheKey, out var cached)
            && DateTime.UtcNow - cached.At < TimeSpan.FromHours(2))
        {
            percent = cached.Percent;
            charging = cached.Charging;
        }

        return Obs(coll, name, DeviceKind.Headset, percent, charging, "sony-pulse-3d");
    }

    private static DeviceObservation? ReadInzone(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, SonyInzoneProtocol.UsagePage) && SafeOutputLength(d) >= SonyInzoneProtocol.ReportLength)
                   ?? devices.FirstOrDefault(d => SafeOutputLength(d) >= SonyInzoneProtocol.ReportLength);
        if (coll is null)
            return PresentRecognized(devices, devices[0], name);

        try
        {
            using var stream = coll.Open();
            stream.ReadTimeout = 500;
            stream.WriteTimeout = 500;
            const ushort transaction = 2;
            Write(stream, SonyInzoneProtocol.BatteryQuery(transaction));
            if (ReadMatch(stream, buf => SonyInzoneProtocol.TryParseBattery(buf, transaction, out _, out _), out var reply)
                && SonyInzoneProtocol.TryParseBattery(reply, transaction, out var percent, out var charging))
                return Obs(coll, name, DeviceKind.Headset, percent, charging, "sony-inzone");
        }
        catch
        {
            return PresentRecognized(devices, coll, name);
        }

        return PresentRecognized(devices, coll, name);
    }

    private static DeviceObservation? ReadInzoneBuds(List<HidDevice> devices, string name)
    {
        foreach (var device in devices.Where(d => SafeInputLength(d) >= 20))
        {
            try
            {
                using var stream = device.Open();
                stream.ReadTimeout = 250;
                var until = DateTime.UtcNow.AddMilliseconds(900);
                var buf = new byte[Math.Max(20, device.GetMaxInputReportLength())];
                while (DateTime.UtcNow < until)
                {
                    int read;
                    try { read = stream.Read(buf); }
                    catch { break; }
                    if (read <= 0)
                        continue;
                    if (SonyInzoneBudsProtocol.TryParse(buf.AsSpan(0, read), out var percent))
                        return Obs(device, name, DeviceKind.Headset, percent, null, "sony-inzone-buds");
                }
            }
            catch
            {
                // next collection
            }
        }

        return PresentRecognized(devices, devices[0], name);
    }

    private static DeviceObservation? ReadEightBitDo(List<HidDevice> devices, string name)
    {
        var sample = devices[0];
        if (EightBitDoBatteryProtocol.CanReadPercent(sample.ProductID))
        {
            foreach (var device in devices.Where(d => SafeInputLength(d) >= 15))
            {
                try
                {
                    using var stream = device.Open();
                    stream.ReadTimeout = 200;
                    var until = DateTime.UtcNow.AddMilliseconds(500);
                    var buf = new byte[Math.Max(15, device.GetMaxInputReportLength())];
                    while (DateTime.UtcNow < until)
                    {
                        int read;
                        try { read = stream.Read(buf); }
                        catch { break; }
                        if (read <= 0)
                            continue;
                        if (EightBitDoBatteryProtocol.TryParse(buf.AsSpan(0, read), sample.ProductID, out var percent, out var charging))
                            return Obs(device, name, DeviceKind.Gamepad, percent, charging, "8bitdo-enhanced");
                    }
                }
                catch
                {
                    // next collection
                }
            }
        }

        return PresentRecognized(devices, sample, name);
    }

    private static DeviceObservation PresentRecognized(List<HidDevice> devices, HidDevice sample, string name)
    {
        var kind = DeviceKindClassifier.FromHardware(sample.VendorID, sample.ProductID, name, CollectUsages(devices));
        return Obs(sample, name, kind == DeviceKind.Generic ? GamingDeviceCatalog.KindOf(sample.VendorID, sample.ProductID) : kind, null, null, "hid-present");
    }

    private static DeviceObservation? ReadGlorious(List<HidDevice> devices, string name)
    {
        if (!GloriousBatteryProtocol.ProductIds.Contains(devices[0].ProductID))
            return null;
        foreach (var device in devices.Where(d => SafeFeatureLength(d) >= 65))
        {
            try
            {
                using var stream = device.Open();
                var query = new byte[Math.Max(65, device.GetMaxFeatureReportLength())];
                GloriousBatteryProtocol.BatteryQuery().CopyTo(query, 0);
                stream.SetFeature(query);
                Thread.Sleep(100);
                var reply = new byte[query.Length];
                stream.GetFeature(reply);
                if (GloriousBatteryProtocol.TryParse(reply, out var percent, out var charging))
                    return Obs(device, name, DeviceKind.Mouse, percent, charging, "glorious-sinowealth");
            }
            catch
            {
                // next
            }
        }

        return null;
    }

    private static DeviceObservation? ReadTelinkKeyboard(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d =>
            HasUsagePair(d, TelinkKeyboardBatteryProtocol.UsagePage, TelinkKeyboardBatteryProtocol.UsageId)
            && SafeInputLength(d) >= TelinkKeyboardBatteryProtocol.ReportLength
            && SafeOutputLength(d) >= TelinkKeyboardBatteryProtocol.ReportLength);
        if (coll is null)
            return null;

        try
        {
            using var stream = coll.Open();
            stream.ReadTimeout = 800;
            stream.WriteTimeout = 500;
            Drain(stream);
            Write(stream, TelinkKeyboardBatteryProtocol.BatteryQuery());
            var buf = new byte[Math.Max(TelinkKeyboardBatteryProtocol.ReportLength, coll.GetMaxInputReportLength())];
            for (var attempt = 0; attempt < 6; attempt++)
            {
                int read;
                try { read = stream.Read(buf); }
                catch { continue; }
                if (read <= 0)
                    continue;
                var reply = buf.AsSpan(0, read);
                if (TelinkKeyboardBatteryProtocol.IsQueryEcho(reply))
                    continue;
                if (!TelinkKeyboardBatteryProtocol.TryParse(reply, out var percent, out var charging))
                    continue;
                return Obs(coll, name, DeviceKind.Keyboard, percent, charging, "telink-keyboard");
            }
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static DeviceObservation? ReadCompx(List<HidDevice> devices, string name)
    {
        var coll = devices.FirstOrDefault(d => HasUsage(d, 0xFF02) && SafeOutputLength(d) == 17 && SafeInputLength(d) == 17);
        if (coll is null)
            return null;
        try
        {
            using var stream = coll.Open();
            stream.ReadTimeout = 400;
            Write(stream, CompxBatteryProtocol.Query(0x03));
            if (!ReadMatch(stream, buf => CompxBatteryProtocol.LinkOnline(buf), out _))
                return null;
            Write(stream, CompxBatteryProtocol.Query(0x04));
            if (ReadMatch(stream, buf => CompxBatteryProtocol.TryParseBattery(buf, out _, out _), out var reply)
                && CompxBatteryProtocol.TryParseBattery(reply, out var percent, out var charging))
                return Obs(coll, name, DeviceKindClassifier.FromHardware(coll.VendorID, coll.ProductID, name), percent, charging, "compx");
        }
        catch
        {
            return null;
        }

        return null;
    }

    private static bool ReadMatch(HidStream stream, Func<byte[], bool> accept, out byte[] reply)
    {
        reply = [];
        var buf = new byte[Math.Max(64, stream.Device.GetMaxInputReportLength())];
        for (var i = 0; i < 6; i++)
        {
            int n;
            try { n = stream.Read(buf); }
            catch { continue; }
            if (n <= 0)
                continue;
            var slice = buf[..n];
            if (!accept(slice))
                continue;
            reply = slice;
            return true;
        }

        return false;
    }

    private static List<uint> CollectUsages(List<HidDevice> devices)
    {
        var usages = new List<uint>();
        foreach (var device in devices)
        {
            try
            {
                foreach (var item in device.GetReportDescriptor().DeviceItems)
                {
                    foreach (var usage in item.Usages.GetAllValues())
                        usages.Add(usage);
                }
            }
            catch
            {
                // ignore unreadable descriptors
            }
        }

        return usages;
    }

    private static bool HasBatteryStrength(HidDevice device)
    {
        try { return HidBatteryStrength.TryFindFeature(device.GetRawReportDescriptor(), out _); }
        catch { return false; }
    }

    private static bool HasUsagePair(HidDevice device, int usagePage, int usageId)
    {
        try
        {
            var descriptor = device.GetReportDescriptor();
            foreach (var item in descriptor.DeviceItems)
            {
                foreach (var usage in item.Usages.GetAllValues())
                {
                    if ((usage >> 16) == usagePage && (usage & 0xFFFF) == usageId)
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
        try { all.AddRange(XboxBatteryScanner.Scan()); } catch { /* keep other sources */ }

        return DeviceIdentity.Collapse(all);
    }
}
