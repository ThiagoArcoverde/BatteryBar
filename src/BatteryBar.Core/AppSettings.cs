namespace BatteryBar.Core;

public enum ThemePreference
{
    System,
    Light,
    Dark,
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

    public bool StartWithWindows { get; init; }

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
        Devices = Devices ?? new Dictionary<string, DeviceSettings>(),
    };
}

/// <summary>Port: persistence for <see cref="AppSettings"/>.</summary>
public interface ISettingsStore
{
    /// <summary>False until the first save: BatteryBar has not run for this user yet.</summary>
    bool Exists { get; }

    Task<AppSettings> LoadAsync(CancellationToken cancellationToken);

    Task SaveAsync(AppSettings settings, CancellationToken cancellationToken);
}
