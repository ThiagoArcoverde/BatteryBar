using System.Text.Json;

namespace BatteryBar.Core.HeadsetControl;

/// <summary>
/// Parses the JSON printed by <c>headsetcontrol -b -o json</c>
/// (https://github.com/Sapd/HeadsetControl), an optional external tool that supports many headsets.
/// </summary>
public static class HeadsetControlOutput
{
    public static IReadOnlyList<BatteryReading> Parse(string json, DateTimeOffset readAt)
    {
        using var document = JsonDocument.Parse(json);
        if (!document.RootElement.TryGetProperty("devices", out var devices) || devices.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var readings = new List<BatteryReading>();
        foreach (var device in devices.EnumerateArray())
        {
            if (!device.TryGetProperty("battery", out var battery)
                || !battery.TryGetProperty("level", out var levelElement)
                || !levelElement.TryGetInt32(out var level)
                || level < 0)
            {
                continue;
            }

            var status = battery.TryGetProperty("status", out var s) ? s.GetString() : null;
            if (status is "BATTERY_UNAVAILABLE")
            {
                continue;
            }

            var name = GetString(device, "device") ?? GetString(device, "product") ?? "Headset";
            var vendorId = ParseId(GetString(device, "id_vendor"));
            var productId = ParseId(GetString(device, "id_product"));
            var id = vendorId is { } v && productId is { } p ? DeviceIds.Usb(v, p) : $"hsc:{name}";

            readings.Add(new BatteryReading(id, name, level, "HeadsetControl", readAt, status == "BATTERY_CHARGING", DeviceKind.Headset));
        }

        return readings;
    }

    private static string? GetString(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static int? ParseId(string? value)
    {
        try
        {
            return string.IsNullOrWhiteSpace(value) ? null : Hid.HexBytes.ParseNumber(value);
        }
        catch (FormatException)
        {
            return null;
        }
    }
}
