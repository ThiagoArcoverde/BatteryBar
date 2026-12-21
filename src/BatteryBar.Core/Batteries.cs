namespace BatteryBar.Core;

/// <summary>A battery level reported by a peripheral at a point in time.</summary>
/// <param name="DeviceId">Stable identifier, used as the key for per-device settings and to merge providers.</param>
/// <param name="Source">Which provider produced the reading, shown to the user for troubleshooting.</param>
public sealed record BatteryReading(
    string DeviceId,
    string Name,
    int Percent,
    string Source,
    DateTimeOffset ReadAt,
    bool? IsCharging = null,
    DeviceKind Kind = DeviceKind.Unknown)
{
    public int Percent { get; } = Math.Clamp(Percent, 0, 100);
}

/// <summary>Port: a source of peripheral battery readings (Bluetooth, HID, external tools...).</summary>
public interface IBatteryProvider
{
    Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken);
}

public enum BatteryLevel
{
    High,
    Medium,
    Low,
}

public static class BatteryLevels
{
    public const int MediumUpperBound = 50;

    public static BatteryLevel Classify(int percent, int alertThreshold) => percent switch
    {
        _ when percent <= alertThreshold => BatteryLevel.Low,
        <= MediumUpperBound => BatteryLevel.Medium,
        _ => BatteryLevel.High,
    };
}

public static class DeviceIds
{
    /// <summary>USB-based providers share this scheme so the same dongle reported twice is merged.</summary>
    public static string Usb(int vendorId, int productId) => $"usb:{vendorId:x4}:{productId:x4}";

    public static string Bluetooth(Guid containerId) => $"bt:{containerId:N}";
}
