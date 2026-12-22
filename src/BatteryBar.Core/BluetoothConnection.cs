using System.Globalization;

namespace BatteryBar.Core;

public enum ConnectionState
{
    Unknown,
    Connected,
    Disconnected,
}

/// <summary>
/// Windows keeps a paired Bluetooth device, and its last battery level, after it disconnects.
/// These rules tell a live level from a leftover one.
/// </summary>
public static class BluetoothConnection
{
    private const string ClassicDevicePrefix = @"BTHENUM\DEV_";
    private const int AddressDigits = 12;

    /// <summary>
    /// Decides from the states of all nodes of one device. One connected node is enough (a dual-mode headset
    /// may use only one of its radios). A device is skipped only when Windows says it is disconnected: if no
    /// state could be read it is still reported, so a missing API or property never hides a working device.
    /// </summary>
    public static bool ShouldReport(IEnumerable<ConnectionState> nodeStates)
    {
        var disconnected = false;
        foreach (var state in nodeStates)
        {
            if (state == ConnectionState.Connected)
            {
                return true;
            }

            disconnected |= state == ConnectionState.Disconnected;
        }

        return !disconnected;
    }

    /// <summary>The address in a classic device node id (<c>BTHENUM\DEV_001122334455\...</c>); null for any other node.</summary>
    public static ulong? ClassicAddress(string instanceId)
    {
        if (!instanceId.StartsWith(ClassicDevicePrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var rest = instanceId.AsSpan(ClassicDevicePrefix.Length);
        var end = rest.IndexOf('\\');
        var digits = end < 0 ? rest : rest[..end];

        return digits.Length == AddressDigits
            && ulong.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var address)
                ? address
                : null;
    }
}
