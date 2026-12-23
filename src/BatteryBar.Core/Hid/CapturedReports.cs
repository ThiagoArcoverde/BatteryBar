namespace BatteryBar.Core.Hid;

/// <summary>An input report that a device sent on its own, once or more.</summary>
/// <param name="Data">Starts at the report ID byte.</param>
/// <param name="Times">How often exactly these bytes arrived.</param>
/// <param name="First">Position of the first arrival among all the reports of the capture.</param>
/// <param name="Last">Position of the last one.</param>
public sealed record CapturedReport(int UsagePage, int Usage, byte[] Data, int Times, int First, int Last);

/// <summary>
/// What a device sent while it was being listened to. Only kept in memory: a report may say more about the user
/// than their battery level.
/// </summary>
public sealed class CapturedReports
{
    // Some collections send thousands of reports per second. By then it is clear which bytes keep changing.
    private const int MaxDistinctPerKind = 512;

    private readonly Lock _lock = new();
    private readonly Dictionary<(int UsagePage, int Usage, string Bytes), CapturedReport> _reports = [];
    private readonly Dictionary<(int UsagePage, int Usage, byte ReportId), int> _distinct = [];
    private int _total;

    /// <summary>Every report that arrived, repeated ones included.</summary>
    public int Total
    {
        get
        {
            lock (_lock)
            {
                return _total;
            }
        }
    }

    public void Add(int usagePage, int usage, ReadOnlySpan<byte> report)
    {
        if (report.IsEmpty)
        {
            return;
        }

        var key = (usagePage, usage, Convert.ToHexString(report));
        lock (_lock)
        {
            var position = _total++;
            if (_reports.TryGetValue(key, out var known))
            {
                _reports[key] = known with { Times = known.Times + 1, Last = position };
                return;
            }

            var kind = (usagePage, usage, report[0]);
            var distinct = _distinct.GetValueOrDefault(kind);
            if (distinct < MaxDistinctPerKind)
            {
                _distinct[kind] = distinct + 1;
                _reports[key] = new CapturedReport(usagePage, usage, report.ToArray(), 1, position, position);
            }
        }
    }

    /// <summary>In order of arrival.</summary>
    public IReadOnlyList<CapturedReport> ToArray()
    {
        lock (_lock)
        {
            return [.. _reports.Values.OrderBy(r => r.First)];
        }
    }
}
