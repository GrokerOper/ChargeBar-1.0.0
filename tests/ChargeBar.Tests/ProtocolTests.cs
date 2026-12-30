using ChargeBar.Core;
using ChargeBar.Core.Protocols;
using Xunit;

namespace ChargeBar.Tests;

public class ProtocolTests
{
    [Fact]
    public void Hid_battery_strength_feature_report_scales_to_percent()
    {
        byte[] descriptor =
        [
            0x05, 0x01, 0x09, 0x06, 0xA1, 0x01,
            0x05, 0x06, 0x09, 0x20,
            0x15, 0x00, 0x25, 0x64,
            0x75, 0x08, 0x95, 0x01,
            0x85, 0x03, 0xB1, 0x02,
            0xC0
        ];
        Assert.True(HidBatteryStrength.TryFindFeature(descriptor, out var field));
        Assert.Equal(3, field.ReportId);
        Assert.True(HidBatteryStrength.TryReadPercent([0x03, 0x4B], field, out var percent));
        Assert.Equal(75, percent);
        Assert.False(HidBatteryStrength.TryReadPercent([0x03, 0xFF], field, out _));
    }

    [Fact]
    public void SteelSeries_documented_replies_parse()
    {
        Assert.True(SteelSeriesBatteryProtocol.TryParseArctis7([0x06, 0x18, 0x38], out var arctis7));
        Assert.Equal(56, arctis7);

        Assert.True(SteelSeriesBatteryProtocol.TryParseArctis1([0x06, 0x12, 0x00, 0x2A], out var arctis1));
        Assert.Equal(42, arctis1);
        Assert.False(SteelSeriesBatteryProtocol.TryParseArctis1([0x06, 0x12, 0x01, 0x2A], out _));

        Assert.True(SteelSeriesBatteryProtocol.TryParseArctis9([0x00, 0x20, 0x00, 0x9A, 0x01], out var arctis9, out var charging9));
        Assert.Equal(100, arctis9);
        Assert.True(charging9);

        var nova5 = new byte[8];
        nova5[0] = 0xB0;
        nova5[1] = 0x01;
        nova5[3] = 0x3C;
        nova5[4] = 0x01;
        Assert.True(SteelSeriesBatteryProtocol.TryParseNova5(nova5, out var n5, out var n5c));
        Assert.Equal(60, n5);
        Assert.True(n5c);

        var nova7 = new byte[8];
        nova7[0] = 0xB0;
        nova7[2] = 0x02;
        nova7[3] = 0x03;
        Assert.True(SteelSeriesBatteryProtocol.TryParseNova7(nova7, 0x2202, out var discrete, out var discreteCharging));
        Assert.Equal(50, discrete);
        Assert.False(discreteCharging);

        nova7[2] = 0x51;
        nova7[3] = 0x01;
        Assert.True(SteelSeriesBatteryProtocol.TryParseNova7(nova7, 0x22A1, out var direct, out var directCharging));
        Assert.Equal(81, direct);
        Assert.True(directCharging);
    }

    [Fact]
    public void HyperX_documented_replies_parse()
    {
        Assert.True(HyperXBatteryProtocol.TryParseCloudAlpha([0x21, 0xBB, 0x0B, 0x4D], 0x0B, out var alpha));
        Assert.Equal(77, alpha);

        var cloudIi = new byte[20];
        cloudIi[0] = 0x06;
        cloudIi[1] = 0xFF;
        cloudIi[2] = 0xBB;
        cloudIi[3] = 0x02;
        cloudIi[7] = 0x40;
        Assert.True(HyperXBatteryProtocol.TryParseCloudIiLevel(cloudIi, out var ii));
        Assert.Equal(64, ii);

        var charge = new byte[20];
        charge[0] = 0x06;
        charge[1] = 0xFF;
        charge[2] = 0xBB;
        charge[3] = 0x03;
        charge[4] = 0x01;
        Assert.True(HyperXBatteryProtocol.TryParseCloudIiCharging(charge, out var iiCharge));
        Assert.True(iiCharge);

        var iii = new byte[8];
        iii[0] = 0x66;
        iii[1] = 0x89;
        iii[2] = 0x0E;
        iii[4] = 0x30;
        Assert.True(HyperXBatteryProtocol.TryParseCloudIiiLevel(iii, out var c3));
        Assert.Equal(48, c3);

        var iiis = new byte[8];
        iiis[0] = 0x0C;
        iiis[5] = 0x06;
        iiis[6] = 0x59;
        Assert.True(HyperXBatteryProtocol.TryParseCloudIiiS(iiis, 0x06, out var c3s));
        Assert.Equal(89, c3s);

        var kingston = new byte[8];
        kingston[0] = 0x0B;
        kingston[2] = 0xBB;
        kingston[3] = 0x02;
        kingston[7] = 0x2C;
        Assert.True(HyperXBatteryProtocol.TryParseKingstonCloudIi(kingston, 0x02, out var king));
        Assert.Equal(44, king);
    }

    [Fact]
    public void Corsair_documented_replies_parse()
    {
        Assert.True(CorsairBatteryProtocol.TryParseVoid([0x64, 0x00, 0x16, 0xB1, 0x01], out var voidPercent, out var voidCharging));
        Assert.Equal(22, voidPercent);
        Assert.False(voidCharging);
        Assert.True(CorsairBatteryProtocol.TryParseVoid([0x64, 0x00, 0x96, 0xB1, 0x05], out var mic, out var charging));
        Assert.Equal(22, mic);
        Assert.True(charging);

        Assert.True(CorsairBatteryProtocol.TryParseHs80([0x01, 0x01, 0x02, 0x00, 0x48, 0x03], 0x09, out var hs80));
        Assert.Equal(84, hs80);
    }

    [Fact]
    public void PlayStation_and_xbox_levels_parse()
    {
        var dualSense = new byte[64];
        dualSense[0] = 0x01;
        dualSense[53] = 0x17;
        Assert.True(PlayStationBatteryProtocol.TryParse(dualSense, 0x0CE6, out var ds, out var dsCharge));
        Assert.Equal(75, ds);
        Assert.True(dsCharge);

        var dualShock = new byte[64];
        dualShock[0] = 0x01;
        dualShock[30] = 0x04;
        Assert.True(PlayStationBatteryProtocol.TryParse(dualShock, 0x09CC, out var d4, out var d4Charge));
        Assert.Equal(45, d4);
        Assert.False(d4Charge);

        Assert.True(XboxBatteryProtocol.TryMap(XboxBatteryProtocol.TypeAlkaline, XboxBatteryProtocol.LevelMedium, out var xbox));
        Assert.Equal(66, xbox);
        Assert.False(XboxBatteryProtocol.TryMap(XboxBatteryProtocol.TypeWired, XboxBatteryProtocol.LevelFull, out _));
    }

    [Fact]
    public void Compx_and_glorious_replies_parse()
    {
        var reply = CompxBatteryProtocol.Query(0x04);
        reply[5] = 0x02;
        reply[6] = 0x5F;
        reply[7] = 0x00;
        var sum = 0;
        for (var i = 0; i < 16; i++)
            sum += reply[i];
        reply[16] = (byte)(0x55 - (sum & 0xFF));
        Assert.True(CompxBatteryProtocol.TryParseBattery(reply, out var percent, out var charging));
        Assert.Equal(95, percent);
        Assert.False(charging);

        var glorious = new byte[65];
        glorious[1] = 0xA1;
        glorious[6] = 0x83;
        glorious[7] = 0x00;
        glorious[8] = 0x4E;
        Assert.True(GloriousBatteryProtocol.TryParse(glorious, out var g, out var gc));
        Assert.Equal(78, g);
        Assert.False(gc);
    }

    [Fact]
    public void Razer_catalog_prefers_openrazer_transaction_id()
    {
        Assert.True(RazerClassicCatalog.TryGetTransactionId(0x00AB, out var mouse));
        Assert.Equal(0x1F, mouse);
        Assert.True(RazerClassicCatalog.TryGetTransactionId(0x025C, out var keyboard));
        Assert.Equal(0x9F, keyboard);
        Assert.Equal(0x9F, RazerClassicCatalog.TransactionOrder(0x025C)[0]);
        Assert.Contains((byte)0x1F, RazerClassicCatalog.TransactionOrder(0x1234));
    }

    [Fact]
    public void Telink_keyboard_accepts_confirmed_61_percent_and_rejects_junk()
    {
        var query = TelinkKeyboardBatteryProtocol.BatteryQuery();
        Assert.Equal(64, query.Length);
        Assert.Equal(new byte[] { 0x04, 0x20, 0x00, 0x1A, 0x06 }, query[..5]);
        Assert.All(query[5..], b => Assert.Equal(0, b));

        byte[] confirmed = [0x04, 0x20, 0x00, 0x1A, 0x06, 0x00, 0x00, 0x00, 0x3D, 0x00];
        Assert.True(TelinkKeyboardBatteryProtocol.TryParse(confirmed, out var percent, out var charging));
        Assert.Equal(61, percent);
        Assert.False(charging);

        byte[] junk = [0x04, 0xAA, 0x00, 0xAA, 0x00, 0x00, 0x00, 0x00, 0xFF, 0x00];
        Assert.False(TelinkKeyboardBatteryProtocol.TryParse(junk, out _, out _));

        Assert.True(TelinkKeyboardBatteryProtocol.IsQueryEcho(query));
        Assert.False(TelinkKeyboardBatteryProtocol.IsQueryEcho(confirmed));
        Assert.False(TelinkKeyboardBatteryProtocol.TryParse(query, out _, out _));

        byte[] zero = [0x04, 0x20, 0x00, 0x1A, 0x06, 0x00, 0x00, 0x00, 0x00, 0x00];
        Assert.False(TelinkKeyboardBatteryProtocol.TryParse(zero, out _, out _));
        byte[] full = [0x04, 0x20, 0x00, 0x1A, 0x06, 0x00, 0x00, 0x00, 0x65, 0x00];
        Assert.False(TelinkKeyboardBatteryProtocol.TryParse(full, out _, out _));

        byte[] chargingReply = [0x04, 0x20, 0x00, 0x1A, 0x06, 0x00, 0x00, 0x00, 0x3D, 0x02];
        Assert.True(TelinkKeyboardBatteryProtocol.TryParse(chargingReply, out _, out var onCable));
        Assert.True(onCable);

        byte[] unknownState = [0x04, 0x20, 0x00, 0x1A, 0x06, 0x00, 0x00, 0x00, 0x3D, 0x01];
        Assert.True(TelinkKeyboardBatteryProtocol.TryParse(unknownState, out var kept, out var unknown));
        Assert.Equal(61, kept);
        Assert.Null(unknown);

        Assert.True(TelinkKeyboardBatteryProtocol.Matches(0x05AC, 0x024F));
        Assert.True(TelinkKeyboardBatteryProtocol.Matches(0x05AC, 0x0256));
        Assert.False(TelinkKeyboardBatteryProtocol.Matches(0x05AC, 0x024E));
    }

    [Fact]
    public void Undocumented_user_devices_stay_visible_without_a_percent()
    {
        Assert.True(WirelessPresence.ShouldShow(0x05AC, 0x024F, "Wireless Gaming Keyboard", DeviceKind.Keyboard, false, false));
        Assert.True(WirelessPresence.ShouldShow(0x05AC, 0x0256, "2.4G Wireless Receiver", DeviceKind.Keyboard, false, true));
        Assert.True(WirelessPresence.ShouldShow(0x2EA8, 0x2203, "Wings Tech Gaming Mouse", DeviceKind.Mouse, false, false));
        Assert.False(WirelessPresence.ShouldShow(0x1234, 0x0001, "USB Keyboard", DeviceKind.Keyboard, false, false));
        Assert.Equal(DeviceKind.Keyboard, DeviceKindClassifier.FromHardware(0x05AC, 0x024F, "Wireless Gaming Keyboard"));
        Assert.Equal(DeviceKind.Mouse, DeviceKindClassifier.FromHardware(0x2EA8, 0x2203, "Wings Tech Gaming Mouse"));
        Assert.Equal("ARDOR GAMING Spirit", WirelessPresence.PresentName(0x05AC, 0x0256, "2.4G Wireless Receiver"));
    }

    [Fact]
    public void Logitech_feature_index_accepts_report_id_and_bare_payload()
    {
        Assert.True(LogitechHidppProtocol.TryReadFeatureIndex([0x11, 0x01, 0x00, 0x0A, 0x06], 0x01, out var withId));
        Assert.Equal(6, withId);
        Assert.True(LogitechHidppProtocol.TryReadFeatureIndex([0xFF, 0x00, 0x0A, 0x05], 0xFF, out var bare));
        Assert.Equal(5, bare);
    }
}
