namespace BatteryBar.Core;

public sealed record MonitorSnapshot(IReadOnlyList<BatteryReading> Readings, IReadOnlyList<LowBatteryAlert> Alerts);

/// <summary>Reads every provider, merges duplicates and evaluates alerts. The caller owns the polling cadence.</summary>
public sealed class BatteryMonitor(IEnumerable<IBatteryProvider> providers)
{
    private readonly IBatteryProvider[] _providers = providers.ToArray();
    private readonly LowBatteryAlerts _alerts = new();

    public async Task<MonitorSnapshot> RefreshAsync(AppSettings settings, CancellationToken cancellationToken)
    {
        var merged = new Dictionary<string, BatteryReading>(StringComparer.Ordinal);

        foreach (var provider in _providers)
        {
            IReadOnlyList<BatteryReading> readings;
            try
            {
                readings = await provider.ReadAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // One failing source must not hide devices reported by the others.
                continue;
            }

            foreach (var reading in readings)
            {
                merged.TryAdd(reading.DeviceId, reading);
            }
        }

        var ordered = merged.Values
            .Select(r => r.Kind == DeviceKind.Unknown ? r with { Kind = DeviceKinds.FromName(r.Name) } : r)
            .OrderBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return new MonitorSnapshot(ordered, _alerts.Evaluate(ordered, settings));
    }


}
