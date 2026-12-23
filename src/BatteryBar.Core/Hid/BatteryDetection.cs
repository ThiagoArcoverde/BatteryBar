namespace BatteryBar.Core.Hid;

public enum DetectionResult
{
    /// <summary>The device sent nothing that follows the level.</summary>
    None,

    /// <summary>See <see cref="BatteryDetection.Found"/>.</summary>
    One,

    /// <summary>More than one byte has the level. Only another level can tell which one is the battery.</summary>
    Several,
}

/// <summary>
/// The search for the battery level of one device, which may take two levels, hours apart. Between them it only
/// remembers the candidates, not the reports.
/// </summary>
public sealed class BatteryDetection
{
    private IReadOnlyList<LevelCandidate> _candidates = [];

    /// <summary>The level at which several candidates were found. The next one has to be different.</summary>
    public int? AmbiguousAt { get; private set; }

    /// <summary>Never set while the result is ambiguous.</summary>
    public LevelCandidate? Found { get; private set; }

    /// <param name="level">What the user sees in the vendor software, 1 to 100.</param>
    public DetectionResult Observe(int level, IReadOnlyList<CapturedReport> reports)
    {
        if (level == AmbiguousAt)
        {
            throw new ArgumentException("The same level cannot tell the candidates apart.", nameof(level));
        }

        Found = null;
        if (AmbiguousAt is not null)
        {
            if (reports.Count == 0)
            {
                // The device was off or asleep, which says nothing about the candidates.
                return DetectionResult.None;
            }

            // Bytes that followed the battery from one level to another carry the same information.
            Found = LevelSearch.Narrow(_candidates, reports, level).FirstOrDefault();
            Reset();
            return Found is null ? DetectionResult.None : DetectionResult.One;
        }

        var candidates = LevelSearch.Find(reports, level);
        var usual = candidates.Where(c => c.Max == 100).ToArray();
        switch (usual.Length > 0 ? usual : candidates)
        {
            case []:
                return DetectionResult.None;

            case [var only]:
                Found = only;
                return DetectionResult.One;

            default:
                // On every scale: the usual one may turn out to be a coincidence.
                _candidates = candidates;
                AmbiguousAt = level;
                return DetectionResult.Several;
        }
    }

    private void Reset()
    {
        _candidates = [];
        AmbiguousAt = null;
    }
}
