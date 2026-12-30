namespace ChargeBar.Core;

public static class DeviceIdentity
{
    public static string PhysicalKey(string? id, string? hardwareKey)
    {
        if (TryBlackShark(hardwareKey, id, out var serial))
            return serial.Length > 0 ? "blackshark-v3x:" + serial : "blackshark-v3x";
        if (TryParseHid(hardwareKey, out var vid, out var pid, out _)
            || TryParseHid(id, out vid, out pid, out _))
        {
            if (vid == 0x05AC && pid is 0x024F or 0x0256)
                return "ardor-spirit-keyboard";
        }

        return string.IsNullOrWhiteSpace(hardwareKey) ? id ?? "" : hardwareKey;
    }

    public static bool SameDevice(string? leftId, string? leftKey, string? rightId, string? rightKey)
    {
        var left = PhysicalKey(leftId, leftKey);
        var right = PhysicalKey(rightId, rightKey);
        if (left.Length == 0 || right.Length == 0)
            return false;
        if (string.Equals(left, right, StringComparison.OrdinalIgnoreCase))
            return true;

        return IsBlackSharkKey(left) && IsBlackSharkKey(right)
               && (left.Equals("blackshark-v3x", StringComparison.OrdinalIgnoreCase)
                   || right.Equals("blackshark-v3x", StringComparison.OrdinalIgnoreCase));
    }

    public static List<DeviceObservation> Collapse(IEnumerable<DeviceObservation> observations)
    {
        var items = observations.ToList();
        var serial = SoleBlackSharkSerial(items.Select(item => PhysicalKey(item.Id, item.HardwareKey)));
        return items
            .GroupBy(item => ResolvedKey(item.Id, item.HardwareKey, serial), StringComparer.OrdinalIgnoreCase)
            .Select(MergeObservations)
            .ToList();
    }

    public static List<KnownDevice> CollapseRemembered(IEnumerable<KnownDevice> devices)
    {
        var items = devices.ToList();
        var serial = SoleBlackSharkSerial(items.Select(item => PhysicalKey(item.Id, item.HardwareKey)));
        return items
            .GroupBy(item => ResolvedKey(item.Id, item.HardwareKey, serial), StringComparer.OrdinalIgnoreCase)
            .Select(MergeRemembered)
            .ToList();
    }

    private static string ResolvedKey(string? id, string? hardwareKey, string? soleSerial)
    {
        var key = PhysicalKey(id, hardwareKey);
        if (soleSerial is not null && key.Equals("blackshark-v3x", StringComparison.OrdinalIgnoreCase))
            return "blackshark-v3x:" + soleSerial;
        return key;
    }

    private static string? SoleBlackSharkSerial(IEnumerable<string> keys)
    {
        var serials = keys
            .Where(key => key.StartsWith("blackshark-v3x:", StringComparison.OrdinalIgnoreCase))
            .Select(key => key["blackshark-v3x:".Length..])
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        return serials.Count == 1 ? serials[0] : null;
    }

    private static DeviceObservation MergeObservations(IGrouping<string, DeviceObservation> group)
    {
        var items = group.ToList();
        if (items.Count == 1)
            return WithPhysicalKey(items[0], group.Key);

        var chosen = items
            .OrderByDescending(item => item.Connected)
            .ThenByDescending(item => item.Charging == true)
            .ThenByDescending(item => item.Percent.HasValue)
            .ThenByDescending(item => IsCableIdentity(item.Id, item.HardwareKey))
            .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .First();

        var charging = items.Any(item => item.Charging == true)
            ? true
            : chosen.Charging;
        var percent = chosen.Percent ?? items.Select(item => item.Percent).FirstOrDefault(value => value.HasValue);
        var name = StableName(items.Select(item => item.Name));

        return new DeviceObservation
        {
            Id = chosen.Id,
            Name = name,
            Kind = chosen.Kind,
            Transport = chosen.Transport,
            Percent = percent,
            Charging = charging,
            Connected = items.Any(item => item.Connected),
            Source = chosen.Source,
            HardwareKey = group.Key
        };
    }

    private static KnownDevice MergeRemembered(IGrouping<string, KnownDevice> group)
    {
        var items = group.ToList();
        var chosen = items
            .OrderByDescending(item => item.State != LinkState.Offline)
            .ThenByDescending(item => item.Charging == true)
            .ThenByDescending(item => item.LastSeen ?? DateTimeOffset.MinValue)
            .ThenBy(item => item.Id, StringComparer.OrdinalIgnoreCase)
            .First();

        chosen.HardwareKey = group.Key;
        chosen.Name = StableName(items.Select(item => item.Name));
        chosen.Percent ??= items.Select(item => item.Percent).FirstOrDefault(value => value.HasValue);
        if (items.Any(item => item.Charging == true))
            chosen.Charging = true;
        if (items.Any(item => item.State != LinkState.Offline))
            chosen.State = items.Any(item => item.State == LinkState.Online) ? LinkState.Online : LinkState.Sleeping;
        chosen.Nickname ??= items.Select(item => item.Nickname).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        if (string.IsNullOrWhiteSpace(chosen.Icon) || chosen.Icon == "auto")
        {
            var icon = items.Select(item => item.Icon).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value) && value != "auto");
            if (icon is not null)
                chosen.Icon = icon;
        }

        return chosen;
    }

    private static DeviceObservation WithPhysicalKey(DeviceObservation item, string key) => new()
    {
        Id = item.Id,
        Name = item.Name,
        Kind = item.Kind,
        Transport = item.Transport,
        Percent = item.Percent,
        Charging = item.Charging,
        Connected = item.Connected,
        Source = item.Source,
        HardwareKey = key
    };

    private static string StableName(IEnumerable<string> names)
    {
        var list = names.Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        return list.FirstOrDefault(name => name.Contains("Spirit", StringComparison.OrdinalIgnoreCase) || name.Contains("ARDOR", StringComparison.OrdinalIgnoreCase))
               ?? list.FirstOrDefault(name => !name.Contains("USB", StringComparison.OrdinalIgnoreCase))
               ?? list.FirstOrDefault()
               ?? "";
    }

    private static bool IsCableIdentity(string? id, string? hardwareKey)
    {
        return TryParseHid(hardwareKey, out _, out var pid, out _) && pid is 0x1022 or 0x0256
               || TryParseHid(id, out _, out pid, out _) && pid is 0x1022 or 0x0256;
    }

    private static bool IsBlackSharkKey(string key) =>
        key.Equals("blackshark-v3x", StringComparison.OrdinalIgnoreCase)
        || key.StartsWith("blackshark-v3x:", StringComparison.OrdinalIgnoreCase);

    private static bool TryBlackShark(string? hardwareKey, string? id, out string serial)
    {
        serial = "";
        if (TryParseHid(hardwareKey, out var vid, out var pid, out serial) && vid == 0x1532 && pid is 0x1021 or 0x1022)
            return true;
        return TryParseHid(id, out vid, out pid, out serial) && vid == 0x1532 && pid is 0x1021 or 0x1022;
    }

    private static bool TryParseHid(string? value, out int vid, out int pid, out string serial)
    {
        vid = 0;
        pid = 0;
        serial = "";
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var parts = value.Split(':');
        if (parts.Length < 3 || !parts[0].Equals("hid", StringComparison.OrdinalIgnoreCase))
            return false;
        if (!int.TryParse(parts[1], System.Globalization.NumberStyles.HexNumber, null, out vid))
            return false;
        if (!int.TryParse(parts[2], System.Globalization.NumberStyles.HexNumber, null, out pid))
            return false;
        if (parts.Length >= 4)
            serial = parts[3];
        return true;
    }
}
