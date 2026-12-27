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

/// <summary>How heavy the outline around the percentage is.</summary>
public enum OutlineStrength
{
    None,
    Thin,
    Normal,
    Thick,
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

    [JsonConverter(typeof(TolerantEnumConverter<PercentageSize>))]
    public PercentageSize PercentageSize { get; init; } = PercentageSize.Small;

    [JsonConverter(typeof(TolerantEnumConverter<OutlineStrength>))]
    public OutlineStrength? OutlineStrength { get; init; }

    /// <summary>
    /// The user's choice for every size. Until there is one, only Number only is outlined: in the other sizes the
    /// outline hides part of the device glyph, so it has to be asked for.
    /// </summary>
    [JsonIgnore]
    public OutlineStrength EffectiveOutline =>
        OutlineStrength ?? (PercentageSize == PercentageSize.NumberOnly ? Core.OutlineStrength.Normal : Core.OutlineStrength.None);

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
        OutlineStrength = OutlineStrength is { } outline && !Enum.IsDefined(outline) ? Core.OutlineStrength.None : OutlineStrength,
        Devices = Devices ?? new Dictionary<string, DeviceSettings>(),
    };
}

// A misspelled value in a hand-edited file must not fail the whole file and reset every other setting.
internal sealed class TolerantEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override bool HandleNull => true;

    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return Enum.TryParse<T>(reader.GetString(), ignoreCase: true, out var named) ? named : default;
            case JsonTokenType.Number:
                return reader.TryGetInt32(out var number) ? (T)Enum.ToObject(typeof(T), number) : default;
            default:
                reader.Skip();
                return default;
        }
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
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
