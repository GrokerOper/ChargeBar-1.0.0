using System.Runtime.Versioning;
using ChargeBar.Core;
using ChargeBar.Core.Protocols;
using HidSharp;

namespace ChargeBar.Windows;

[SupportedOSPlatform("windows")]
internal static class HidBatteryScanner
{
    private static readonly HashSet<int> BlackSharkPaPids = [0x0555, 0x0556, 0x0583, 0x0A49];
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

        foreach (var group in devices.GroupBy(d => $"{d.VendorID:X4}:{d.ProductID:X4}:{SafeSerial(d)}"))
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
                else if (sample.VendorID == 0x1D57 && sample.ProductID is 0xFA60 or 0xFA65)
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

        if (BlackSharkPaPids.Contains(pid))
        {
            var vendor = devices.FirstOrDefault(d => HasUsage(d, 0xFF00) && d.GetMaxOutputReportLength() >= 64)
                         ?? devices.FirstOrDefault(d => d.GetMaxOutputReportLength() >= 64);
            if (vendor is not null && TryPa(vendor, out var percent, out var charging))
                return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-pa");
        }

        if (BlackSharkMediaTekPids.Contains(pid))
        {
            var vendor = devices.FirstOrDefault(d => HasUsage(d, 0xFF14) && d.GetMaxOutputReportLength() >= 64)
                         ?? devices.FirstOrDefault(d => d.GetMaxOutputReportLength() >= 64);
            if (vendor is not null && TryMediaTek(vendor, out var percent, out var charging))
                return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-mediatek");
        }

        if (BlackShark2020Pids.Contains(pid))
        {
            var vendor = devices.FirstOrDefault(d => d.GetMaxFeatureReportLength() >= 9);
            if (vendor is not null && Try2020(vendor, out var percent, out var charging))
                return Obs(sample, friendly, DeviceKind.Headset, percent, charging, "razer-2020");
        }

        foreach (var device in devices.Where(d => d.GetMaxFeatureReportLength() >= 91))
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

    private static bool TryPa(HidDevice device, out int percent, out bool? charging)
    {
        percent = 0;
        charging = null;
        using var stream = device.Open();
        stream.ReadTimeout = 350;
        stream.WriteTimeout = 350;
        Write(stream, BlackSharkPaProtocol.RemoteMode(true));
        Thread.Sleep(40);
        Write(stream, BlackSharkPaProtocol.RemoteMode(true));
        Thread.Sleep(40);
        Write(stream, BlackSharkPaProtocol.Query(0x21));
        var battery = 0;
        if (!ReadUntil(stream, buf => BlackSharkPaProtocol.TryParseReply(buf, 0x21, out battery), 6))
        {
            Write(stream, BlackSharkPaProtocol.RemoteMode(false));
            return false;
        }
        percent = battery;

        Write(stream, BlackSharkPaProtocol.Query(0x2A));
        var chargeFlag = 0;
        if (ReadUntil(stream, buf => BlackSharkPaProtocol.TryParseReply(buf, 0x2A, out chargeFlag), 4))
            charging = chargeFlag != 0;

        Write(stream, BlackSharkPaProtocol.RemoteMode(false));
        return true;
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

    private static DeviceObservation? ReadArdorReceiver(List<HidDevice> devices, string name)
    {
        var battery = devices.FirstOrDefault(d => HasUsage(d, 0x000A) && d.GetMaxInputReportLength() >= 5);
        if (battery is null)
            return null;

        int? confirmed = null;
        int? candidate = null;
        var votes = 0;
        try
        {
            using var stream = battery.Open();
            stream.ReadTimeout = 200;
            var until = DateTime.UtcNow.AddMilliseconds(1600);
            var buf = new byte[Math.Max(8, battery.GetMaxInputReportLength())];
            while (DateTime.UtcNow < until)
            {
                int read;
                try { read = stream.Read(buf); }
                catch { break; }
                if (read < 4) continue;
                var pct = ArdorTierProtocol.Decode(buf.AsSpan(0, read));
                if (pct is null) continue;
                if (candidate == pct) votes++;
                else { candidate = pct; votes = 1; }
                if (votes >= 2) { confirmed = pct; break; }
            }
        }
        catch
        {
            // receiver busy
        }

        var label = name.Contains("ARDOR", StringComparison.OrdinalIgnoreCase) || name.Contains("Spirit", StringComparison.OrdinalIgnoreCase)
            ? name
            : "ARDOR 2.4G";
        return Obs(battery, label, DeviceKindClassifier.FromName(label, DeviceKind.Keyboard), confirmed, null, "ardor-tier");
    }

    private static DeviceObservation? ReadSinoWealth(List<HidDevice> devices, string name)
    {
        foreach (var device in devices.Where(d => d.GetMaxFeatureReportLength() == 8 && HasUsage(d, 0xFF00)))
        {
            try
            {
                using var stream = device.Open();
                stream.SetFeature(SinoWealthProtocol.LinkQuery());
                Thread.Sleep(100);
                var link = new byte[8];
                stream.GetFeature(link);
                if (!SinoWealthProtocol.LinkReady(link))
                    continue;
                stream.SetFeature(SinoWealthProtocol.BatteryQuery());
                Thread.Sleep(100);
                var reply = new byte[8];
                stream.GetFeature(reply);
                if (SinoWealthProtocol.TryParseBattery(reply, out var percent, out var charging))
                    return Obs(device, name, DeviceKindClassifier.FromName(name, DeviceKind.Mouse), percent, charging, "sinowealth");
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

    private static string StableId(HidDevice device)
    {
        var serial = SafeSerial(device);
        return string.IsNullOrWhiteSpace(serial)
            ? $"hid:{device.VendorID:x4}:{device.ProductID:x4}"
            : $"hid:{device.VendorID:x4}:{device.ProductID:x4}:{serial}";
    }

    private static string FriendlyName(HidDevice device, string name)
    {
        if (device.VendorID == 0x1532 && (name.Contains("BlackShark", StringComparison.OrdinalIgnoreCase) || BlackSharkPaPids.Contains(device.ProductID) || BlackSharkMediaTekPids.Contains(device.ProductID) || BlackShark2020Pids.Contains(device.ProductID)))
            return string.IsNullOrWhiteSpace(name) || name.Contains("USB", StringComparison.OrdinalIgnoreCase) ? "Razer BlackShark" : name;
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
