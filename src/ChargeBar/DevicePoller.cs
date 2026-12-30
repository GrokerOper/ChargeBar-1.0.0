using ChargeBar.Core;

namespace ChargeBar;

internal sealed class DevicePoller
{
    private readonly bool _demo;
    private readonly DeviceRegistry _registry = new();
    private readonly object _gate = new();
    private CancellationTokenSource? _cts;
    private readonly DemoScanner _demoScanner = new();
    private int _scanning;

    public DevicePoller(bool demo)
    {
        _demo = demo;
        _registry.Load(Program.Settings.Remembered);
        _registry.ApplyOverrides(Program.Settings.Devices);
    }

    public event Action<IReadOnlyList<KnownDevice>>? Updated;

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => Loop(_cts.Token));
    }

    public void RefreshNow() => _ = Task.Run(() => Tick());

    public IReadOnlyList<KnownDevice> Current()
    {
        lock (_gate)
            return _registry.Snapshot();
    }

    private async Task Loop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            Tick();
            var delay = Math.Clamp(Program.Settings.PollSeconds, 3, 120);
            try { await Task.Delay(TimeSpan.FromSeconds(delay), token); }
            catch (TaskCanceledException) { break; }
        }
    }

    private void Tick()
    {
        if (Interlocked.Exchange(ref _scanning, 1) == 1)
            return;

        try
        {
            TickCore();
        }
        finally
        {
            Interlocked.Exchange(ref _scanning, 0);
        }
    }

    private void TickCore()
    {
        IReadOnlyList<DeviceObservation> observations;
        try
        {
            observations = _demo ? _demoScanner.Scan() : ChargeBar.Windows.WindowsDeviceScanner.Scan();
        }
        catch
        {
            observations = Array.Empty<DeviceObservation>();
        }

        List<KnownDevice> snapshot;
        lock (_gate)
        {
            _registry.ApplyObservations(observations, DateTimeOffset.Now, Program.Settings.KeepOfflineDevices);
            _registry.ApplyOverrides(Program.Settings.Devices);
            snapshot = _registry.Snapshot();
        }

        lock (Program.SettingsGate)
        {
            Program.Settings.Remembered = snapshot.Select(CloneRemembered).ToList();
            try { Program.Store.Save(Program.Settings); } catch { /* disk busy */ }
        }

        Updated?.Invoke(snapshot);
    }

    private static KnownDevice CloneRemembered(KnownDevice d) => new()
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

internal sealed class DemoScanner
{
    private int _tick;
    private bool _spiritOnline = true;
    private bool _headsetOnline = true;

    public IReadOnlyList<DeviceObservation> Scan()
    {
        _tick++;
        if (_tick % 11 == 0) _spiritOnline = !_spiritOnline;
        if (_tick % 17 == 0) _headsetOnline = !_headsetOnline;

        var list = new List<DeviceObservation>
        {
            new()
            {
                Id = "hid:1532:0555:demo",
                Name = "Razer BlackShark",
                Kind = DeviceKind.Headset,
                Transport = "2.4 ГГц",
                Percent = _headsetOnline ? 76 : null,
                Charging = false,
                Connected = _headsetOnline,
                Source = "demo",
                HardwareKey = "razer-blackshark"
            },
            new()
            {
                Id = "hid:ardor:spirit:demo",
                Name = "ARDOR GAMING Spirit",
                Kind = DeviceKind.Keyboard,
                Transport = "2.4 ГГц",
                Percent = _spiritOnline ? 50 : null,
                Charging = false,
                Connected = _spiritOnline,
                Source = "demo",
                HardwareKey = "ardor-spirit"
            },
            new()
            {
                Id = "bt:demo-mouse",
                Name = "Wireless Mouse",
                Kind = DeviceKind.Mouse,
                Transport = "Bluetooth",
                Percent = 91,
                Charging = true,
                Connected = true,
                Source = "demo",
                HardwareKey = "demo-mouse"
            }
        };
        return list;
    }

    public void SetHeadset(bool online) => _headsetOnline = online;
    public void SetSpirit(bool online) => _spiritOnline = online;
}
