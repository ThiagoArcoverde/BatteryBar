using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryBar.Core.Hid;

public enum HidReportKind
{
    Input,
    Output,
    Feature,
}

/// <summary>The report the host sends to ask the device for its battery. Absent for devices that push it.</summary>
public sealed record HidRequest
{
    public HidReportKind Type { get; init; } = HidReportKind.Output;

    /// <summary>Hex bytes, first byte is the report ID (00 when the device uses none). Padded with zeros to the report length.</summary>
    public required string Data { get; init; }
}

/// <summary>Where the battery is in the device's answer.</summary>
public sealed record HidResponse
{
    public HidReportKind Type { get; init; } = HidReportKind.Input;

    /// <summary>Hex prefix that identifies the answer, starting at the report ID byte; "??" matches any byte. Empty accepts any report.</summary>
    public string Match { get; init; } = "";

    /// <summary>Offset of the battery byte, counting the report ID byte as 0.</summary>
    public int BatteryOffset { get; init; }

    /// <summary>Raw value that means 100%. Most devices use 100; some use 255 or a 0-4 scale.</summary>
    public int BatteryMax { get; init; } = 100;

    /// <summary>Smallest raw value that is a real level; lower values mean "unknown".</summary>
    public int BatteryMin { get; init; }

    /// <summary>Offset of a status byte (charging, full, asleep...), if the device has one.</summary>
    public int? StatusOffset { get; init; }

    /// <summary>Status values (hex) that mean "charging".</summary>
    public IReadOnlyList<string> ChargingStatus { get; init; } = [];

    /// <summary>Status values (hex) that mean "plugged in and full": reported as 100% charging.</summary>
    public IReadOnlyList<string> FullStatus { get; init; } = [];

    /// <summary>Status values (hex) whose battery byte is meaningless, e.g. headset asleep or off.</summary>
    public IReadOnlyList<string> IgnoreStatus { get; init; } = [];
}

/// <summary>
/// A decoded answer. <see cref="Percent"/> is null when the device only told its state
/// (e.g. "charging") without a usable level.
/// </summary>
public readonly record struct HidBatteryState(int? Percent, bool? IsCharging);

/// <summary>
/// Declarative description of a vendor-specific HID battery protocol, loaded from JSON so a new
/// device needs a profile file instead of a code change.
/// </summary>
public sealed record HidBatteryProfile
{
    public string? Name { get; init; }

    /// <summary>Device type for the tray icon: mouse, keyboard, headset, controller, speaker...</summary>
    public DeviceKind Kind { get; init; }

    public required string VendorId { get; init; }

    public required IReadOnlyList<string> ProductIds { get; init; }

    /// <summary>Selects the HID collection (interface) that speaks the protocol. Optional when the device has one.</summary>
    public string? UsagePage { get; init; }

    public string? Usage { get; init; }

    /// <summary>Absent for devices that push their battery on their own: the collection is then listened to continuously.</summary>
    public HidRequest? Request { get; init; }

    public required HidResponse Response { get; init; }

    public int TimeoutMs { get; init; } = 1000;

    /// <summary>For pushed reports: how long the last one stays valid. Once it expires the device is treated as off.</summary>
    public int MaxAgeSeconds { get; init; } = 600;

    public bool IsPassive => Request is null;

    public int VendorIdValue => HexBytes.ParseNumber(VendorId);

    public bool Matches(int vendorId, int productId, int usagePage, int usage) =>
        vendorId == VendorIdValue
        && ProductIds.Any(p => HexBytes.ParseNumber(p) == productId)
        && (UsagePage is null || HexBytes.ParseNumber(UsagePage) == usagePage)
        && (Usage is null || HexBytes.ParseNumber(Usage) == usage);

    /// <summary>Builds the request report, padded to the device's report length.</summary>
    public byte[]? BuildRequest(int reportLength)
    {
        if (Request is null)
        {
            return null;
        }

        var data = HexBytes.Parse(Request.Data);
        var report = new byte[Math.Max(reportLength, data.Length)];
        data.CopyTo(report, 0);
        return report;
    }

    public bool TryDecode(ReadOnlySpan<byte> report, out HidBatteryState state)
    {
        state = default;
        var response = Response;

        if (report.Length <= response.BatteryOffset || !HexPattern.IsPrefixOf(response.Match, report))
        {
            return false;
        }

        bool? charging = null;
        var full = false;
        if (response.StatusOffset is { } statusOffset)
        {
            if (statusOffset >= report.Length)
            {
                return false;
            }

            var status = report[statusOffset];
            if (Contains(response.IgnoreStatus, status))
            {
                return false;
            }

            full = Contains(response.FullStatus, status);
            charging = full || Contains(response.ChargingStatus, status);
        }

        var max = Math.Max(response.BatteryMax, 1);
        var raw = report[response.BatteryOffset];
        int? percent = raw >= response.BatteryMin && raw <= max
            ? (int)Math.Round(raw * 100.0 / max, MidpointRounding.AwayFromZero)
            : null;

        if (full)
        {
            percent = 100;
        }

        if (percent is null && charging != true)
        {
            // Out-of-range values are how many devices signal "asleep" or "unknown".
            return false;
        }

        state = new HidBatteryState(percent, charging);
        return true;
    }

    private static bool Contains(IReadOnlyList<string> values, byte status) =>
        values.Any(v => HexBytes.ParseNumber(v) == status);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>Parses a profile file, which may hold one profile or an array of them.</summary>
    public static IReadOnlyList<HidBatteryProfile> ParseJson(string json)
    {
        using var document = JsonDocument.Parse(json, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });

        return document.RootElement.ValueKind == JsonValueKind.Array
            ? document.RootElement.Deserialize<HidBatteryProfile[]>(JsonOptions) ?? []
            : [document.RootElement.Deserialize<HidBatteryProfile>(JsonOptions)!];
    }
}

/// <summary>Hex byte patterns where "??" is a wildcard byte, e.g. "03 ?? 40".</summary>
public static class HexPattern
{
    public static bool IsPrefixOf(string pattern, ReadOnlySpan<byte> data)
    {
        var tokens = Tokens(pattern);
        if (data.Length < tokens.Count)
        {
            return false;
        }

        for (var i = 0; i < tokens.Count; i++)
        {
            if (tokens[i] is { } expected && data[i] != expected)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>First byte of the pattern, used as the report ID of a feature request.</summary>
    public static byte FirstByteOrZero(string pattern) => Tokens(pattern) is [{ } first, ..] ? first : (byte)0;

    private static List<byte?> Tokens(string? pattern)
    {
        var compact = new string((pattern ?? "").Where(c => c == '?' || Uri.IsHexDigit(c)).ToArray());
        if (compact.Length % 2 != 0)
        {
            throw new FormatException($"Hex pattern has an odd number of digits: '{pattern}'.");
        }

        var tokens = new List<byte?>(compact.Length / 2);
        for (var i = 0; i < compact.Length; i += 2)
        {
            var pair = compact.Substring(i, 2);
            tokens.Add(pair == "??" ? null : byte.Parse(pair, NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }

        return tokens;
    }
}

public static class HexBytes
{
    /// <summary>Parses "06 FF 0a", "06FF0A" or "06-FF-0A".</summary>
    public static byte[] Parse(string? hex)
    {
        if (string.IsNullOrWhiteSpace(hex))
        {
            return [];
        }

        var digits = new string(hex.Where(Uri.IsHexDigit).ToArray());
        if (digits.Length % 2 != 0)
        {
            throw new FormatException($"Hex string has an odd number of digits: '{hex}'.");
        }

        return Convert.FromHexString(digits);
    }

    /// <summary>Parses a hexadecimal number, with or without the 0x prefix ("0x046D" or "046D").</summary>
    public static int ParseNumber(string value)
    {
        var trimmed = value.Trim();
        if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            trimmed = trimmed[2..];
        }

        return int.Parse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }
}
