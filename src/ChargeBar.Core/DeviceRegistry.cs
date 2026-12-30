namespace ChargeBar.Core;

public sealed class DeviceRegistry
{
    private readonly Dictionary<string, KnownDevice> _devices = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyCollection<KnownDevice> Devices => _devices.Values;

    public void Load(IEnumerable<KnownDevice> remembered)
    {
        _devices.Clear();
        foreach (var device in DeviceIdentity.CollapseRemembered(remembered))
        {
            if (string.IsNullOrWhiteSpace(device.Id))
                continue;
            _devices[device.Id] = Clone(device);
        }
    }

    public void ApplyObservations(IEnumerable<DeviceObservation> observations, DateTimeOffset now, bool keepOffline)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var observation in DeviceIdentity.Collapse(observations))
        {
            if (string.IsNullOrWhiteSpace(observation.Id))
                continue;

            var id = ResolveId(observation);
            seen.Add(id);

            if (!_devices.TryGetValue(id, out var device))
            {
                device = new KnownDevice
                {
                    Id = id,
                    Icon = "auto",
                    Order = _devices.Count
                };
                _devices[id] = device;
            }

            if (!string.IsNullOrWhiteSpace(observation.Name))
                device.Name = observation.Name;
            device.Kind = observation.Kind == DeviceKind.Generic
                ? DeviceKindClassifier.FromName(device.DisplayName, device.Kind)
                : observation.Kind;
            if (!string.IsNullOrWhiteSpace(observation.Transport))
                device.Transport = observation.Transport;
            if (!string.IsNullOrWhiteSpace(observation.Source))
                device.Source = observation.Source;
            if (!string.IsNullOrWhiteSpace(observation.HardwareKey))
                device.HardwareKey = observation.HardwareKey;

            if (observation.Percent is >= 0 and <= 100)
            {
                device.Percent = observation.Percent;
                device.LastBatteryAt = now;
            }

            if (observation.Charging.HasValue)
                device.Charging = observation.Charging;

            if (observation.Connected)
            {
                device.State = observation.Percent.HasValue || device.Percent.HasValue
                    ? LinkState.Online
                    : LinkState.Sleeping;
                device.LastSeen = now;
            }
            else
            {
                device.State = LinkState.Offline;
            }
        }

        foreach (var device in _devices.Values)
        {
            if (seen.Contains(device.Id))
                continue;

            device.State = LinkState.Offline;
            device.Charging = false;
        }

        if (!keepOffline)
        {
            var drop = _devices.Values
                .Where(d => d.State == LinkState.Offline && d.LastSeen is null)
                .Select(d => d.Id)
                .ToList();
            foreach (var id in drop)
                _devices.Remove(id);
        }
    }

    public void ApplyOverrides(IReadOnlyDictionary<string, DeviceOverride> overrides)
    {
        foreach (var device in _devices.Values)
        {
            if (!overrides.TryGetValue(device.Id, out var ov))
                continue;
            device.Nickname = ov.Nickname;
            device.Hidden = ov.Hidden;
            device.Order = ov.Order;
            device.Icon = string.IsNullOrWhiteSpace(ov.Icon) ? "auto" : ov.Icon;
            device.CustomIconPath = ov.CustomIconPath;
        }
    }

    public List<KnownDevice> Snapshot(bool includeHidden = false)
    {
        return _devices.Values
            .Where(d => includeHidden || !d.Hidden)
            .OrderBy(d => d.Order)
            .ThenBy(d => d.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(Clone)
            .ToList();
    }

    public List<KnownDevice> ExportRemembered() =>
        _devices.Values.Select(Clone).OrderBy(d => d.Order).ToList();

    private string ResolveId(DeviceObservation observation)
    {
        if (_devices.ContainsKey(observation.Id))
            return observation.Id;

        var matches = _devices.Values
            .Where(d => DeviceIdentity.SameDevice(d.Id, d.HardwareKey, observation.Id, observation.HardwareKey))
            .ToList();
        var exact = matches.FirstOrDefault(d =>
            string.Equals(
                DeviceIdentity.PhysicalKey(d.Id, d.HardwareKey),
                DeviceIdentity.PhysicalKey(observation.Id, observation.HardwareKey),
                StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
            return exact.Id;
        if (matches.Count == 1)
            return matches[0].Id;

        return observation.Id;
    }

    private static KnownDevice Clone(KnownDevice d) => new()
    {
        Id = d.Id,
        Name = d.Name,
        Nickname = d.Nickname,
        Kind = d.Kind,
        Transport = d.Transport,
        Percent = d.Percent,
        Charging = d.Charging,
        State = d.State,
        LastSeen = d.LastSeen,
        LastBatteryAt = d.LastBatteryAt,
        Source = d.Source,
        HardwareKey = d.HardwareKey,
        Hidden = d.Hidden,
        Order = d.Order,
        Icon = d.Icon,
        CustomIconPath = d.CustomIconPath
    };
}
