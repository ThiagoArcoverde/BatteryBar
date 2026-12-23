using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryBar.Core;

public enum ThemePreference
{
    System,
    Light,
    Dark,
}

/// <summary>How much of the tray icon the percentage takes.</summary>
public enum PercentageSize
{
    Small,
    Large,
    NumberOnly,
}

public sealed record DeviceSettings
{
    /// <summary>Overrides <see cref="AppSettings.DefaultThreshold"/> when set.</summary>
    public int? Threshold { get; init; }

    public bool AlertsEnabled { get; init; } = true;

    public bool ShowInTray { get; init; } = true;

    /// <summary>Overrides the detected device type (icon) when set.</summary>
    public DeviceKind? Kind { get; init; }
}

public sealed record AppSettings
{
    public const int MinThreshold = 1;
    public const int MaxThreshold = 99;
    public const int MinPollSeconds = 15;

    /// <summary>Master switch: when off no device alerts, whatever its own setting.</summary>
    public bool AlertsEnabled { get; init; } = true;

    public int DefaultThreshold { get; init; } = 20;

    public int PollIntervalSeconds { get; init; } = 60;

    public ThemePreference Theme { get; init; } = ThemePreference.System;

    [JsonConverter(typeof(PercentageSizeConverter))]
    public PercentageSize PercentageSize { get; init; } = PercentageSize.Small;

    public bool StartWithWindows { get; init; }

    /// <summary>Off by default: BatteryBar makes no network request the user did not ask for.</summary>
    public bool CheckForUpdates { get; init; }

    public IReadOnlyDictionary<string, DeviceSettings> Devices { get; init; } =
        new Dictionary<string, DeviceSettings>();

    public DeviceSettings For(string deviceId) =>
        Devices.TryGetValue(deviceId, out var settings) ? settings : new DeviceSettings();

    /// <summary>The type to show: the user's choice, else what was detected.</summary>
    public DeviceKind KindFor(BatteryReading reading) => For(reading.DeviceId).Kind ?? reading.Kind;

    public int ThresholdFor(string deviceId) =>
        Math.Clamp(For(deviceId).Threshold ?? DefaultThreshold, MinThreshold, MaxThreshold);

    public AppSettings WithDevice(string deviceId, DeviceSettings settings) => this with
    {
        Devices = new Dictionary<string, DeviceSettings>(Devices) { [deviceId] = settings },
    };

    /// <summary>Clamps values that may have been hand-edited in the settings file.</summary>
    public AppSettings Normalized() => this with
    {
        DefaultThreshold = Math.Clamp(DefaultThreshold, MinThreshold, MaxThreshold),
        PollIntervalSeconds = Math.Max(PollIntervalSeconds, MinPollSeconds),
        PercentageSize = Enum.IsDefined(PercentageSize) ? PercentageSize : PercentageSize.Small,
        Devices = Devices ?? new Dictionary<string, DeviceSettings>(),
    };
}

// A misspelled value in a hand-edited file must not fail the whole file and reset every other setting.
internal sealed class PercentageSizeConverter : JsonConverter<PercentageSize>
{
    public override bool HandleNull => true;

    public override PercentageSize Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return Enum.TryParse<PercentageSize>(reader.GetString(), ignoreCase: true, out var named) ? named : default;
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var number) ? (PercentageSize)number : default;
            default:
                reader.Skip();
                return default;
        }
    }

    public override void Write(Utf8JsonWriter writer, PercentageSize value, JsonSerializerOptions options) =>
        writer.WriteStringValue(value.ToString());
}

/// <summary>Port: persistence for <see cref="AppSettings"/>.</summary>
public interface ISettingsStore
{
    /// <summary>False until the first save: BatteryBar has not run for this user yet.</summary>
    bool Exists { get; }

    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}
