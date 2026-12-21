namespace BatteryBar.Core;

public sealed record LowBatteryAlert(BatteryReading Reading, int Threshold);

/// <summary>
/// Decides when to raise a low-battery alert. A device alerts once when it reaches its
/// threshold and is re-armed only after it climbs <see cref="RearmMargin"/> points above it,
/// so a level oscillating around the threshold does not spam notifications.
/// </summary>
public sealed class LowBatteryAlerts
{
    public const int RearmMargin = 5;

    private readonly HashSet<string> _alerted = new(StringComparer.Ordinal);

    public IReadOnlyList<LowBatteryAlert> Evaluate(IEnumerable<BatteryReading> readings, AppSettings settings)
    {
        var alerts = new List<LowBatteryAlert>();

        foreach (var reading in readings)
        {
            var threshold = settings.ThresholdFor(reading.DeviceId);

            if (reading.Percent >= threshold + RearmMargin)
            {
                _alerted.Remove(reading.DeviceId);
                continue;
            }

            // While muted a device is not marked as alerted, so turning alerts back on warns about devices already low.
            if (reading.Percent <= threshold
                && settings.AlertsEnabled
                && settings.For(reading.DeviceId).AlertsEnabled
                && _alerted.Add(reading.DeviceId))
            {
                alerts.Add(new LowBatteryAlert(reading, threshold));
            }
        }

        return alerts;
    }
}
