namespace BatteryBar.Core.Hid;

/// <summary>
/// Turns decoded states into readings, filling in the last known level for devices that stop
/// reporting it while charging.
/// </summary>
public sealed class LastKnownLevels
{
    private readonly Dictionary<string, int> _levels = new(StringComparer.Ordinal);
    private readonly Lock _lock = new();

    public void Forget(string deviceId)
    {
        lock (_lock)
        {
            _levels.Remove(deviceId);
        }
    }

    public BatteryReading? ToReading(string deviceId, string name, HidBatteryState state, string source, DateTimeOffset now, DeviceKind kind = DeviceKind.Unknown)
    {
        lock (_lock)
        {
            int percent;
            if (state.Percent is { } known)
            {
                _levels[deviceId] = known;
                percent = known;
            }
            else if (_levels.TryGetValue(deviceId, out var last))
            {
                percent = last;
            }
            else
            {
                return null;
            }

            return new BatteryReading(deviceId, name, percent, source, now, state.IsCharging, kind);
        }
    }
}
