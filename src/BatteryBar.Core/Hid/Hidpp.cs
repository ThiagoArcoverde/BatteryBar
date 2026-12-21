namespace BatteryBar.Core.Hid;

/// <summary>
/// Logitech HID++ 2.0 framing and battery decoding (receivers: Unifying, Lightspeed, Bolt; and devices
/// plugged in directly). Constants and layouts follow the public Solaar implementation.
/// </summary>
public static class Hidpp
{
    public const byte ShortReportId = 0x10;
    public const byte LongReportId = 0x11;
    public const int LongReportLength = 20;

    /// <summary>Device index of a device plugged in directly (cable or its own Bluetooth link).</summary>
    public const byte DirectDevice = 0xFF;

    /// <summary>Our software id, echoed in replies; 0 is reserved for notifications.</summary>
    public const byte SoftwareId = 0x0A;

    public const ushort RootFeature = 0x0000;
    public const ushort DeviceNameFeature = 0x0005;
    public const ushort BatteryStatusFeature = 0x1000;
    public const ushort BatteryVoltageFeature = 0x1001;
    public const ushort UnifiedBatteryFeature = 0x1004;

    /// <summary>Preferred first: unified battery gives a percentage on newer devices.</summary>
    public static IReadOnlyList<ushort> BatteryFeatures { get; } = [UnifiedBatteryFeature, BatteryStatusFeature, BatteryVoltageFeature];

    private const byte Hidpp20Error = 0xFF;
    private const byte Hidpp10Error = 0x8F;

    public static byte[] Request(byte device, byte featureIndex, byte function, params byte[] parameters)
    {
        var report = new byte[LongReportLength];
        report[0] = LongReportId;
        report[1] = device;
        report[2] = featureIndex;
        report[3] = (byte)((function << 4) | SoftwareId);
        parameters.AsSpan(0, Math.Min(parameters.Length, LongReportLength - 4)).CopyTo(report.AsSpan(4));
        return report;
    }

    /// <summary>
    /// Classifies an incoming report against a pending request: the reply's parameters, an error,
    /// or unrelated traffic (notifications, other software's requests) to skip.
    /// </summary>
    public static HidppReply Match(ReadOnlySpan<byte> report, byte device, byte featureIndex, byte function)
    {
        if (report.Length < 5 || (report[0] != ShortReportId && report[0] != LongReportId) || report[1] != device)
        {
            return HidppReply.Unrelated;
        }

        var functionAndSoftware = (byte)((function << 4) | SoftwareId);
        if ((report[2] == Hidpp20Error || report[2] == Hidpp10Error) && report[3] == featureIndex && report[4] == functionAndSoftware)
        {
            return HidppReply.Error;
        }

        return report[2] == featureIndex && report[3] == functionAndSoftware
            ? new HidppReply(HidppReplyKind.Reply, report[4..].ToArray())
            : HidppReply.Unrelated;
    }

    /// <summary>Root feature, function 0: the index a feature has on this device, 0 when unsupported.</summary>
    public static byte[] GetFeatureIndexRequest(byte device, ushort feature) =>
        Request(device, 0, 0, (byte)(feature >> 8), (byte)feature);

    /// <summary>Function that reads the battery for each battery feature.</summary>
    public static byte BatteryFunction(ushort feature) => feature == UnifiedBatteryFeature ? (byte)1 : (byte)0;

    public static HidBatteryState? DecodeBattery(ushort feature, ReadOnlySpan<byte> parameters) => feature switch
    {
        UnifiedBatteryFeature => DecodeUnified(parameters),
        BatteryStatusFeature => DecodeStatus(parameters),
        BatteryVoltageFeature => DecodeVoltage(parameters),
        _ => null,
    };

    /// <summary>0x1004: [state of charge %, level flags, status].</summary>
    public static HidBatteryState? DecodeUnified(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || IsError(p[2]))
        {
            return null;
        }

        int percent = p[0] != 0 ? p[0] : p[1] switch
        {
            8 => 90,
            4 => 50,
            2 => 20,
            1 => 5,
            _ => 0,
        };
        return Finish(percent, p[2]);
    }

    /// <summary>0x1000: [discharge level %, next level, status].</summary>
    public static HidBatteryState? DecodeStatus(ReadOnlySpan<byte> p) =>
        p.Length < 3 || IsError(p[2]) ? null : Finish(p[0], p[2]);

    /// <summary>0x1001: [voltage mV (big endian, 2 bytes), flags]; bit 7 charging, low bits 01 = full.</summary>
    public static HidBatteryState? DecodeVoltage(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3)
        {
            return null;
        }

        var millivolts = (p[0] << 8) | p[1];
        var charging = (p[2] & 0x80) != 0;
        var full = charging && (p[2] & 0x03) == 0x01;
        return new HidBatteryState(full ? 100 : VoltageToPercent(millivolts), charging);
    }

    // Discharge curve used by Solaar for 0x1001 devices (most Lightspeed mice report only voltage).
    private static readonly (int Millivolts, int Percent)[] VoltageCurve =
    [
        (4186, 100), (4067, 90), (3989, 80), (3922, 70), (3859, 60), (3811, 50), (3778, 40),
        (3751, 30), (3717, 20), (3671, 10), (3646, 5), (3579, 2), (3500, 0),
    ];

    public static int VoltageToPercent(int millivolts)
    {
        if (millivolts >= VoltageCurve[0].Millivolts)
        {
            return 100;
        }

        for (var i = 1; i < VoltageCurve.Length; i++)
        {
            var (vLow, pLow) = VoltageCurve[i];
            if (millivolts >= vLow)
            {
                var (vHigh, pHigh) = VoltageCurve[i - 1];
                return (int)Math.Round(pLow + (pHigh - pLow) * (millivolts - vLow) / (double)(vHigh - vLow), MidpointRounding.AwayFromZero);
            }
        }

        return 0;
    }

    /// <summary>Device type from the DEVICE_NAME feature (function 2).</summary>
    public static DeviceKind KindFromDeviceType(byte type) => type switch
    {
        0 or 2 => DeviceKind.Keyboard,
        3 or 4 or 5 => DeviceKind.Mouse,
        8 => DeviceKind.Headset,
        _ => DeviceKind.Unknown,
    };

    // Status: 0 discharging, 1 recharging, 2 almost full, 3 full, 4 slow recharge, 5+ battery/thermal errors.
    private static bool IsError(byte status) => status is >= 5 and <= 7;

    private static HidBatteryState Finish(int percent, byte status)
    {
        var charging = status is 1 or 2 or 3 or 4;
        if (status == 3)
        {
            percent = 100;
        }

        return new HidBatteryState(percent > 0 ? Math.Min(percent, 100) : null, charging);
    }
}

public enum HidppReplyKind
{
    Unrelated,
    Reply,
    Error,
}

public sealed record HidppReply(HidppReplyKind Kind, byte[] Parameters)
{
    public static HidppReply Unrelated { get; } = new(HidppReplyKind.Unrelated, []);
    public static HidppReply Error { get; } = new(HidppReplyKind.Error, []);
}
