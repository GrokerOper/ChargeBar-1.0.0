using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using ChargeBar.Core;
using ChargeBar.Core.Protocols;

namespace ChargeBar.Windows;

[SupportedOSPlatform("windows")]
internal static class XboxBatteryScanner
{
    private const uint ErrorSuccess = 0;
    private const byte BatteryDevTypeGamepad = 0;

    public static List<DeviceObservation> Scan()
    {
        var result = new List<DeviceObservation>();
        for (uint slot = 0; slot < 4; slot++)
        {
            if (XInputGetState(slot, out _) != ErrorSuccess)
                continue;
            int? percent = null;
            if (XInputGetBatteryInformation(slot, BatteryDevTypeGamepad, out var info) == ErrorSuccess)
            {
                if (info.BatteryType is XboxBatteryProtocol.TypeDisconnected or XboxBatteryProtocol.TypeWired)
                    continue;
                if (XboxBatteryProtocol.TryMap(info.BatteryType, info.BatteryLevel, out var mapped))
                    percent = mapped;
            }
            var id = $"xinput:{slot}";
            result.Add(new DeviceObservation
            {
                Id = id,
                Name = $"Xbox Controller {slot + 1}",
                Kind = DeviceKind.Gamepad,
                Transport = "Xbox Wireless",
                Percent = percent,
                Connected = true,
                Source = "xinput",
                HardwareKey = id
            });
        }

        return result;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputState
    {
        public uint PacketNumber;
        public ushort Buttons;
        public byte LeftTrigger;
        public byte RightTrigger;
        public short ThumbLX;
        public short ThumbLY;
        public short ThumbRX;
        public short ThumbRY;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct XInputBatteryInformation
    {
        public byte BatteryType;
        public byte BatteryLevel;
    }

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState")]
    private static extern uint XInputGetState(uint dwUserIndex, out XInputState state);

    [DllImport("xinput1_4.dll", EntryPoint = "XInputGetBatteryInformation")]
    private static extern uint XInputGetBatteryInformation(uint dwUserIndex, byte devType, out XInputBatteryInformation battery);
}
