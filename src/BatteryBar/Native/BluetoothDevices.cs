using System.Runtime.InteropServices;
using BatteryBar.Core;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Native;

internal static class BluetoothDevices
{
    /// <summary>
    /// Connection state of the classic devices Windows remembers, by address. Never starts an inquiry (radio scan).
    /// Empty when there is no radio or no Bluetooth support. The API does not cover LE devices.
    /// </summary>
    public static IReadOnlyDictionary<ulong, ConnectionState> ClassicConnectionStates()
    {
        var states = new Dictionary<ulong, ConnectionState>();
        var search = new BluetoothDeviceSearchParams
        {
            Size = Marshal.SizeOf<BluetoothDeviceSearchParams>(),
            ReturnAuthenticated = true,
            ReturnRemembered = true,
            ReturnConnected = true,
        };
        var device = new BluetoothDeviceInfo { Size = Marshal.SizeOf<BluetoothDeviceInfo>() };

        try
        {
            var find = BluetoothFindFirstDevice(ref search, ref device);
            if (find == IntPtr.Zero)
            {
                return states;
            }

            try
            {
                do
                {
                    // With several radios a device can be listed once per radio.
                    if (device.Connected || !states.ContainsKey(device.Address))
                    {
                        states[device.Address] = device.Connected ? ConnectionState.Connected : ConnectionState.Disconnected;
                    }
                }
                while (BluetoothFindNextDevice(find, ref device));
            }
            finally
            {
                BluetoothFindDeviceClose(find);
            }
        }
        catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
        {
            // Windows editions without Bluetooth support: the state stays unknown.
        }

        return states;
    }
}
