using ChargeBar.Core;
using ChargeBar.Core.Protocols;
using Xunit;

namespace ChargeBar.Tests;

public class CoreTests
{
    [Fact]
    public void Registry_keeps_device_after_disconnect_and_restores_same_id()
    {
        var registry = new DeviceRegistry();
        var now = DateTimeOffset.Parse("2026-12-30T12:00:00Z");
        registry.ApplyObservations(
        [
            new DeviceObservation
            {
                Id = "hid:1532:0555",
                Name = "Razer BlackShark",
                Kind = DeviceKind.Headset,
                Percent = 76,
                Connected = true,
                HardwareKey = "hid:1532:0555"
            }
        ], now, keepOffline: true);

        registry.ApplyObservations([], now.AddSeconds(8), keepOffline: true);
        var offline = registry.Snapshot().Single();
        Assert.Equal(LinkState.Offline, offline.State);
        Assert.Equal(76, offline.Percent);

        registry.ApplyObservations(
        [
            new DeviceObservation
            {
                Id = "hid:1532:0555:NEWPATH",
                Name = "Razer BlackShark",
                Kind = DeviceKind.Headset,
                Percent = 74,
                Connected = true,
                HardwareKey = "hid:1532:0555"
            }
        ], now.AddSeconds(16), keepOffline: true);

        var back = registry.Snapshot().Single();
        Assert.Equal("hid:1532:0555", back.Id);
        Assert.Equal(LinkState.Online, back.State);
        Assert.Equal(74, back.Percent);
    }

    [Fact]
    public void Placement_sits_after_weather_on_bottom_taskbar()
    {
        var taskbar = new ScreenRect(0, 1032, 1920, 48);
        var placed = TaskbarPlacement.PlaceAfterWeather(taskbar, 160, 32, 188, 8, 0);
        Assert.Equal(196, placed.X);
        Assert.Equal(1040, placed.Y);
    }

    [Fact]
    public void Razer_classic_request_crc_and_battery_parse()
    {
        var req = RazerClassicProtocol.BuildRequest(0x1F, 0x07, 0x80);
        Assert.Equal(0x1F, req[1]);
        Assert.Equal(0x02 ^ 0x07 ^ 0x80, req[88]);

        var reply = new byte[90];
        reply[0] = 0x02;
        reply[6] = 0x07;
        reply[7] = 0x80;
        reply[9] = 255;
        Assert.True(RazerClassicProtocol.TryReadBattery(reply, out var percent));
        Assert.Equal(100, percent);
    }

    [Fact]
    public void BlackShark_pa_reply_reads_percent()
    {
        var reply = new byte[64];
        reply[0] = 0x02;
        reply[1] = 0x0E;
        reply[2] = (byte)'P';
        reply[3] = (byte)'I';
        reply[12] = 0x21;
        reply[13] = 0x01;
        reply[14] = 0x01;
        reply[15] = 0x4B;
        Assert.True(BlackSharkPaProtocol.TryParseReply(reply, 0x21, out var value));
        Assert.Equal(75, value);
    }

    [Fact]
    public void Ardor_tier_decode()
    {
        Assert.Equal(50, ArdorTierProtocol.Decode([0x03, 0x00, 0x40, 0x33, 0x07]));
        Assert.Equal(75, ArdorTierProtocol.Decode([0x03, 0x00, 0x40, 0x73, 0x08]));
        Assert.Equal(25, ArdorTierProtocol.Decode([0x03, 0x00, 0x40, 0x13, 0x00]));
        Assert.Equal(100, ArdorTierProtocol.Decode([0x03, 0x00, 0x40, 0xF3, 0x00]));
        Assert.Equal(100, ArdorTierProtocol.Decode([0x03, 0x55, 0x40, 0x01, 0x64]));
        Assert.Equal(54, ArdorTierProtocol.Decode([0x03, 0x2C, 0x40, 0x01, 0x36]));
        Assert.Equal(50, ArdorTierProtocol.Decode([0x03, 0x00, 0x40, 0x33, 0x07]));
    }

    [Fact]
    public void Settings_keep_remembered_devices_after_reload()
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-remember-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(dir);
        var settings = new AppSettings();
        settings.Remembered.Add(new KnownDevice
        {
            Id = "hid:ardor:spirit",
            Name = "ARDOR GAMING Spirit",
            Kind = DeviceKind.Keyboard,
            Percent = 50,
            State = LinkState.Offline,
            HardwareKey = "ardor-spirit"
        });
        settings.Devices["hid:ardor:spirit"] = new DeviceOverride { Nickname = "Spirit", Icon = "keyboard" };
        store.Save(settings);

        var loaded = store.Load();
        Assert.Single(loaded.Remembered);
        Assert.Equal(50, loaded.Remembered[0].Percent);
        Assert.Equal(LinkState.Offline, loaded.Remembered[0].State);
        Assert.Equal("Spirit", loaded.Devices["hid:ardor:spirit"].Nickname);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Settings_roundtrip( )
    {
        var dir = Path.Combine(Path.GetTempPath(), "chargebar-test-" + Guid.NewGuid().ToString("N"));
        var store = new SettingsStore(dir);
        var settings = new AppSettings { OffsetX = 12, ShowNames = true };
        settings.Devices["bt:abc"] = new DeviceOverride { Nickname = "Spirit", Icon = "keyboard" };
        store.Save(settings);
        var loaded = store.Load();
        Assert.Equal(12, loaded.OffsetX);
        Assert.True(loaded.ShowNames);
        Assert.Equal("Spirit", loaded.Devices["bt:abc"].Nickname);
        Directory.Delete(dir, true);
    }

    [Fact]
    public void Registry_shows_one_headset_when_receiver_and_cable_are_both_present()
    {
        var registry = new DeviceRegistry();
        var now = DateTimeOffset.Parse("2026-12-31T01:20:00Z");
        registry.Load(
        [
            new KnownDevice
            {
                Id = "hid:1532:1021:4d5232353530443430303031333335",
                Name = "BlackShark V3 X PS",
                Kind = DeviceKind.Headset,
                Percent = 76,
                State = LinkState.Online,
                HardwareKey = "hid:1532:1021:4d5232353530443430303031333335"
            },
            new KnownDevice
            {
                Id = "hid:1532:1022:4d5232353530443430303031333335",
                Name = "BlackShark V3 X PS USB",
                Kind = DeviceKind.Headset,
                Percent = 76,
                Charging = true,
                State = LinkState.Online,
                HardwareKey = "hid:1532:1022:4d5232353530443430303031333335"
            }
        ]);

        registry.ApplyObservations(
        [
            new DeviceObservation
            {
                Id = "hid:1532:1021:4d5232353530443430303031333335",
                Name = "BlackShark V3 X PS",
                Kind = DeviceKind.Headset,
                Percent = 76,
                Charging = false,
                Connected = true,
                HardwareKey = "hid:1532:1021:4d5232353530443430303031333335"
            },
            new DeviceObservation
            {
                Id = "hid:1532:1022:4d5232353530443430303031333335",
                Name = "BlackShark V3 X PS USB",
                Kind = DeviceKind.Headset,
                Percent = 76,
                Charging = true,
                Connected = true,
                HardwareKey = "hid:1532:1022:4d5232353530443430303031333335"
            }
        ], now, keepOffline: true);

        var shown = registry.Snapshot().Single();
        Assert.Equal(76, shown.Percent);
        Assert.True(shown.Charging);
        Assert.Equal(LinkState.Online, shown.State);
        Assert.Equal("BlackShark V3 X PS", shown.Name);
    }

    [Fact]
    public void Registry_shows_one_keyboard_when_receiver_and_usb_are_both_present()
    {
        var registry = new DeviceRegistry();
        var now = DateTimeOffset.Parse("2026-12-31T01:23:00Z");
        registry.Load(
        [
            new KnownDevice
            {
                Id = "hid:05ac:024f",
                Name = "Wireless Gaming Keyboard",
                Kind = DeviceKind.Keyboard,
                Percent = 59,
                State = LinkState.Online,
                HardwareKey = "hid:05ac:024f"
            },
            new KnownDevice
            {
                Id = "hid:05ac:0256",
                Name = "ARDOR Spirit",
                Kind = DeviceKind.Keyboard,
                Percent = 67,
                State = LinkState.Online,
                HardwareKey = "hid:05ac:0256"
            }
        ]);

        registry.ApplyObservations(
        [
            new DeviceObservation
            {
                Id = "hid:05ac:024f",
                Name = "Wireless Gaming Keyboard",
                Kind = DeviceKind.Keyboard,
                Percent = 59,
                Connected = true,
                HardwareKey = "hid:05ac:024f"
            },
            new DeviceObservation
            {
                Id = "hid:05ac:0256",
                Name = "ARDOR Spirit",
                Kind = DeviceKind.Keyboard,
                Percent = 67,
                Connected = true,
                HardwareKey = "hid:05ac:0256"
            }
        ], now, keepOffline: true);

        var shown = registry.Snapshot().Single();
        Assert.Equal(67, shown.Percent);
        Assert.Equal("ARDOR Spirit", shown.Name);
        Assert.Equal(LinkState.Online, shown.State);
    }

    [Fact]
    public void Registry_shows_one_headset_when_cable_has_no_serial()
    {
        var registry = new DeviceRegistry();
        var now = DateTimeOffset.Parse("2026-12-31T01:24:00Z");
        registry.Load(
        [
            new KnownDevice
            {
                Id = "hid:1532:1021:4d5232353530443430303031333335",
                Name = "BlackShark V3 X PS",
                Kind = DeviceKind.Headset,
                Percent = 76,
                State = LinkState.Online,
                HardwareKey = "hid:1532:1021:4d5232353530443430303031333335"
            }
        ]);

        registry.ApplyObservations(
        [
            new DeviceObservation
            {
                Id = "hid:1532:1021:4d5232353530443430303031333335",
                Name = "BlackShark V3 X PS",
                Kind = DeviceKind.Headset,
                Percent = 76,
                Charging = false,
                Connected = true,
                HardwareKey = "hid:1532:1021:4d5232353530443430303031333335"
            },
            new DeviceObservation
            {
                Id = "hid:1532:1022",
                Name = "BlackShark V3 X PS USB",
                Kind = DeviceKind.Headset,
                Percent = 76,
                Charging = true,
                Connected = true,
                HardwareKey = "hid:1532:1022"
            }
        ], now, keepOffline: true);

        var shown = registry.Snapshot().Single();
        Assert.Equal(76, shown.Percent);
        Assert.True(shown.Charging);
        Assert.Equal(LinkState.Online, shown.State);
    }

    [Fact]
    public void BlackShark_v3x_reads_level_and_charging_from_feature_reply()
    {
        var battery = BlackSharkV3XProtocol.Query(0x01, 0x80);
        battery[1] = 0x02;
        battery[6] = 0x02;
        battery[10] = 0x3D;
        battery[62] = BlackSharkV3XProtocol.Checksum(battery);
        Assert.True(BlackSharkV3XProtocol.TryReadBattery(battery, 0x01, out var percent));
        Assert.Equal(61, percent);

        var charging = BlackSharkV3XProtocol.Query(0x05, 0x84);
        charging[1] = 0x02;
        charging[6] = 0x02;
        charging[10] = 0x01;
        charging[62] = BlackSharkV3XProtocol.Checksum(charging);
        Assert.True(BlackSharkV3XProtocol.TryReadCharging(charging, 0x05, out var flag));
        Assert.True(flag);

        battery[10] = 0xFF;
        battery[62] = BlackSharkV3XProtocol.Checksum(battery);
        Assert.False(BlackSharkV3XProtocol.TryReadBattery(battery, 0x01, out _));
    }

    [Fact]
    public void Classifier_detects_user_devices()
    {
        Assert.Equal(DeviceKind.Headset, DeviceKindClassifier.FromName("Razer BlackShark V2 Pro"));
        Assert.Equal(DeviceKind.Keyboard, DeviceKindClassifier.FromName("ARDOR GAMING Spirit"));
    }
}
