using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using System.Text.RegularExpressions;
using ChargeBar.Core;

namespace ChargeBar.Windows;

[SupportedOSPlatform("windows")]
internal static class BluetoothBatteryScanner
{
    private static readonly Regex AddressRegex = new(@"DEV_([0-9A-Fa-f]{12})", RegexOptions.Compiled);

    public static List<DeviceObservation> Scan()
    {
        var found = new Dictionary<string, DeviceObservation>(StringComparer.OrdinalIgnoreCase);
        foreach (var enumerator in new string?[] { null, "BTHENUM", "BTHLE", "BTHLEDEVICE" })
            ScanEnumerator(enumerator, found);
        return found.Values.ToList();
    }

    private static void ScanEnumerator(string? enumerator, Dictionary<string, DeviceObservation> found)
    {
        var set = NativeMethods.SetupDiGetClassDevs(IntPtr.Zero, enumerator, IntPtr.Zero, NativeMethods.DIGCF_PRESENT | NativeMethods.DIGCF_ALLCLASSES);
        if (set == IntPtr.Zero || set == new IntPtr(-1))
            return;

        try
        {
            uint index = 0;
            while (true)
            {
                var info = NativeMethods.CreateDeviceInfo();
                if (!NativeMethods.SetupDiEnumDeviceInfo(set, index++, ref info))
                    break;

                var id = ReadInstanceId(set, ref info);
                if (string.IsNullOrWhiteSpace(id))
                    continue;
                if (!id.Contains("BTHENUM", StringComparison.OrdinalIgnoreCase)
                    && !id.Contains("BTHLE", StringComparison.OrdinalIgnoreCase))
                    continue;

                var address = ExtractAddress(id) ?? ExtractAddressFromParent(info.DevInst);
                if (address is null)
                    continue;

                var name = ReadString(set, ref info, NativeMethods.DeviceFriendlyName) ?? "Bluetooth device";
                var percent = ReadBattery(set, ref info, info.DevInst);
                var connected = ReadBool(set, ref info, NativeMethods.DeviceIsConnected) ?? true;
                var key = "bt:" + address.ToLowerInvariant();

                if (found.TryGetValue(key, out var existing))
                {
                    var betterName = PreferName(existing.Name, name);
                    var betterPercent = existing.Percent ?? percent;
                    if (betterPercent != existing.Percent || betterName != existing.Name)
                        found[key] = Clone(existing, betterName, betterPercent, connected || existing.Connected);
                    continue;
                }

                var kind = DeviceKindClassifier.FromName(name);
                if (percent is null && kind == DeviceKind.Generic && !LooksLikePeripheral(name))
                    continue;

                found[key] = new DeviceObservation
                {
                    Id = key,
                    Name = CleanName(name),
                    Kind = kind,
                    Transport = id.Contains("BTHLE", StringComparison.OrdinalIgnoreCase) ? "Bluetooth LE" : "Bluetooth",
                    Percent = percent,
                    Connected = connected,
                    Source = "windows-bluetooth",
                    HardwareKey = key
                };
            }
        }
        finally
        {
            NativeMethods.SetupDiDestroyDeviceInfoList(set);
        }
    }

    private static string PreferName(string current, string candidate)
    {
        if (string.IsNullOrWhiteSpace(candidate))
            return current;
        if (current.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase)
            && !candidate.Contains("Hands-Free", StringComparison.OrdinalIgnoreCase))
            return candidate;
        if (current is "Bluetooth device" && candidate is not "Bluetooth device")
            return candidate;
        return current;
    }

    private static DeviceObservation Clone(DeviceObservation src, string name, int? percent, bool connected) => new()
    {
        Id = src.Id,
        Name = CleanName(name),
        Kind = DeviceKindClassifier.FromName(name, src.Kind),
        Transport = src.Transport,
        Percent = percent,
        Charging = src.Charging,
        Connected = connected,
        Source = src.Source,
        HardwareKey = src.HardwareKey
    };

    private static string? ReadInstanceId(IntPtr set, ref NativeMethods.SP_DEVINFO_DATA info)
    {
        var sb = new StringBuilder(512);
        return NativeMethods.SetupDiGetDeviceInstanceId(set, ref info, sb, sb.Capacity, out _) ? sb.ToString() : null;
    }

    private static string? ExtractAddress(string instanceId)
    {
        var m = AddressRegex.Match(instanceId);
        return m.Success ? m.Groups[1].Value : null;
    }

    private static string? ExtractAddressFromParent(uint devInst)
    {
        var current = devInst;
        for (var i = 0; i < 6; i++)
        {
            if (NativeMethods.CM_Get_Parent(out var parent, current, 0) != 0)
                return null;
            var sb = new StringBuilder(512);
            if (NativeMethods.CM_Get_Device_ID(parent, sb, sb.Capacity, 0) == 0)
            {
                var addr = ExtractAddress(sb.ToString());
                if (addr is not null)
                    return addr;
            }
            current = parent;
        }
        return null;
    }

    private static int? ReadBattery(IntPtr set, ref NativeMethods.SP_DEVINFO_DATA info, uint devInst)
    {
        var direct = ReadPercent(set, ref info);
        if (direct is not null)
            return direct;

        var current = devInst;
        for (var i = 0; i < 6; i++)
        {
            if (NativeMethods.CM_Get_Parent(out var parent, current, 0) != 0)
                return null;
            var sb = new StringBuilder(512);
            if (NativeMethods.CM_Get_Device_ID(parent, sb, sb.Capacity, 0) != 0)
                return null;

            var parentInfo = NativeMethods.CreateDeviceInfo();
            if (NativeMethods.SetupDiOpenDeviceInfo(set, sb.ToString(), IntPtr.Zero, 0, ref parentInfo))
            {
                var percent = ReadPercent(set, ref parentInfo);
                if (percent is not null)
                    return percent;
            }

            current = parent;
        }

        return null;
    }

    private static int? ReadPercent(IntPtr set, ref NativeMethods.SP_DEVINFO_DATA info)
    {
        var typeKey = NativeMethods.BluetoothBattery;
        var buf = new byte[8];
        if (!NativeMethods.SetupDiGetDevicePropertyW(set, ref info, ref typeKey, out var type, buf, (uint)buf.Length, out var required, 0))
            return null;
        if (required == 0)
            return null;
        if (type == NativeMethods.DEVPROP_TYPE_BYTE && buf[0] is >= 1 and <= 100)
            return buf[0];
        if (type == NativeMethods.DEVPROP_TYPE_UINT32)
        {
            var v = BitConverter.ToUInt32(buf, 0);
            if (v is >= 1 and <= 100) return (int)v;
        }
        return null;
    }

    private static bool? ReadBool(IntPtr set, ref NativeMethods.SP_DEVINFO_DATA info, NativeMethods.DEVPROPKEY key)
    {
        var typeKey = key;
        var buf = new byte[4];
        if (!NativeMethods.SetupDiGetDevicePropertyW(set, ref info, ref typeKey, out _, buf, (uint)buf.Length, out var required, 0) || required == 0)
            return null;
        return buf[0] != 0;
    }

    private static string? ReadString(IntPtr set, ref NativeMethods.SP_DEVINFO_DATA info, NativeMethods.DEVPROPKEY key)
    {
        var typeKey = key;
        NativeMethods.SetupDiGetDevicePropertyW(set, ref info, ref typeKey, out _, null, 0, out var needed, 0);
        if (needed == 0)
            return null;
        var buf = new byte[needed];
        typeKey = key;
        if (!NativeMethods.SetupDiGetDevicePropertyW(set, ref info, ref typeKey, out _, buf, needed, out _, 0))
            return null;
        return Encoding.Unicode.GetString(buf).TrimEnd('\0');
    }

    private static bool LooksLikePeripheral(string name)
    {
        var n = name.ToLowerInvariant();
        return n.Contains("blackshark") || n.Contains("spirit") || n.Contains("ardor")
               || n.Contains("keyboard") || n.Contains("headset") || n.Contains("mouse")
               || n.Contains("клавиатур") || n.Contains("наушник") || n.Contains("gamepad")
               || n.Contains("controller") || n.Contains("xbox") || n.Contains("dualsense")
               || n.Contains("dualshock") || n.Contains("геймпад") || n.Contains("buds")
               || n.Contains("wireless");
    }

    private static string CleanName(string name) =>
        name.Replace(" Hands-Free AG", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" Hands-Free", "", StringComparison.OrdinalIgnoreCase)
            .Trim();
}
