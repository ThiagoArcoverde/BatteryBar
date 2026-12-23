namespace BatteryBar.Core.Hid;

public enum ReplugStage
{
    /// <summary>Nothing changed yet.</summary>
    Waiting,

    /// <summary>Something was unplugged and has not come back.</summary>
    Unplugged,

    /// <summary>Something came back, or was plugged in. See <see cref="ReplugDetector.Found"/>.</summary>
    Found,
}

/// <summary>
/// Finds out which device the user means by having it unplugged and plugged back in. Fed with what is connected,
/// again and again, by a caller that owns the pace.
/// </summary>
public sealed class ReplugDetector
{
    // The collections of one device appear one after the other, and a hub brings several devices.
    private const int SettledAfter = 3;

    // Counted per device instead of by path: another USB port gives the same device other paths.
    private readonly Dictionary<string, int> _before;
    private readonly HashSet<string> _unplugged = [];
    private string[] _arrived = [];
    private int _unchanged;

    public ReplugDetector(IEnumerable<HidCollection> connected) => _before = Count(ConnectedDevice.From(connected));

    public ReplugStage Stage { get; private set; }

    public IReadOnlyList<ConnectedDevice> Found { get; private set; } = [];

    public ReplugStage Observe(IEnumerable<HidCollection> connected)
    {
        if (Stage == ReplugStage.Found)
        {
            return Stage;
        }

        var devices = ConnectedDevice.From(connected);
        var now = Count(devices);
        _unplugged.UnionWith(_before.Where(d => now.GetValueOrDefault(d.Key) < d.Value).Select(d => d.Key));

        string[] arrived =
        [
            .. now.Where(d => _unplugged.Contains(d.Key)
                    ? d.Value >= _before[d.Key]
                    : d.Value > _before.GetValueOrDefault(d.Key))
                .Select(d => d.Key).Order(StringComparer.Ordinal),
        ];
        _unchanged = arrived.SequenceEqual(_arrived) ? _unchanged + 1 : 1;
        _arrived = arrived;

        if (arrived.Length > 0 && _unchanged >= SettledAfter)
        {
            Found = devices.Where(d => arrived.Contains(d.Id)).ToArray();
            Stage = ReplugStage.Found;
        }
        else
        {
            Stage = _unplugged.Count > 0 ? ReplugStage.Unplugged : ReplugStage.Waiting;
        }

        return Stage;
    }

    private static Dictionary<string, int> Count(IEnumerable<ConnectedDevice> devices) =>
        devices.ToDictionary(d => d.Id, d => d.Collections.Count);
}
