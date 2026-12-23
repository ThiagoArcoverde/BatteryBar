using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace BatteryBar.Core.Hid;

/// <summary>A byte that may be the battery level.</summary>
/// <param name="Pattern">The bytes before it, from the report ID; null for the ones that change.</param>
/// <param name="Max">Raw value that means 100%.</param>
/// <param name="Percent">The level in the last report.</param>
public sealed record LevelCandidate(int UsagePage, int Usage, IReadOnlyList<byte?> Pattern, int Max, int Percent)
{
    public int Offset => Pattern.Count;

    public string Match => string.Join(' ', Pattern.Select(b => b?.ToString("X2") ?? "??"));

    /// <summary>A profile file that reads this level. It has no request, so it never sends anything to the device.</summary>
    public string ToProfileJson(ConnectedDevice device)
    {
        var profile = new JsonObject { ["name"] = device.Name };
        if (device.Kind != DeviceKind.Unknown)
        {
            profile["kind"] = device.Kind.ToString().ToLowerInvariant();
        }

        profile["vendorId"] = $"0x{device.VendorId:X4}";
        profile["productIds"] = new JsonArray($"0x{device.ProductId:X4}");
        profile["usagePage"] = $"0x{UsagePage:X4}";
        profile["usage"] = $"0x{Usage:X4}";
        profile["response"] = new JsonObject
        {
            ["type"] = "input",
            ["match"] = Match,
            ["batteryOffset"] = Offset,
            ["batteryMax"] = Max,
            // Devices send 0 while they do not know their level.
            ["batteryMin"] = 1,
        };
        return profile.ToJsonString(JsonOptions);
    }

    // Names with accents stay readable; the file is never embedded in HTML.
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
}

/// <summary>
/// Looks for the battery level among captured reports, given the level the user sees. Rather finds nothing than
/// something wrong: an equal number is often a coincidence.
/// </summary>
public static class LevelSearch
{
    // The usual scale first, then the ones known from other devices.
    private static readonly int[] Scales = [100, 255, 10, 4];

    private const int MinTimes = 2;
    private const int MaxOffset = 64;

    // A counter and a checksum. With more unknown bytes, the pattern hardly says which report it is.
    private const int MaxWildcards = 2;

    // A byte that tells kinds of reports apart takes a few values; coordinates and counters take many.
    private const int MaxFixedValues = 8;

    // Reports of one kind that differ, e.g. in a counter, are looked for among this many of the next ones.
    private const int Neighbours = 8;

    /// <returns>The candidates, on the most usual scale first.</returns>
    public static IReadOnlyList<LevelCandidate> Find(IReadOnlyList<CapturedReport> reports, int level)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(level, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 100);

        var kinds = reports
            .GroupBy(r => (r.UsagePage, r.Usage, ReportId: r.Data[0]))
            .OrderBy(g => g.Key)
            .Select(g => g.OrderBy(r => r.First).ToArray())
            .ToArray();
        return
        [
            .. from max in Scales
               from kind in kinds
               let changing = ChangingBytes(kind)
               from offset in Enumerable.Range(1, changing.Length - 1)
               from candidate in FindAt(kind, changing, offset, max, level)
               select candidate,
        ];
    }

    /// <summary>The candidates of an earlier search that also follow the level now that it is another one.</summary>
    public static IReadOnlyList<LevelCandidate> Narrow(
        IReadOnlyList<LevelCandidate> earlier, IReadOnlyList<CapturedReport> reports, int level)
    {
        var kept = new List<LevelCandidate>();
        foreach (var now in Find(reports, level))
        {
            // The bytes before the level may have changed with it, e.g. a voltage.
            var pattern = earlier
                .Where(c => (c.UsagePage, c.Usage, c.Offset, c.Max) == (now.UsagePage, now.Usage, now.Offset, now.Max)
                    && c.Pattern[0] == now.Pattern[0])
                .Select(c => Merge(c.Pattern, now.Pattern))
                .Where(p => Wildcards(p) <= MaxWildcards)
                .OrderBy(Wildcards)
                .FirstOrDefault(p => LevelIn(Matching(reports, now, p), now.Offset, now.Max, level) is not null);
            if (pattern is not null)
            {
                kept.Add(now with { Pattern = pattern });
            }
        }

        return kept;
    }

    private static IEnumerable<CapturedReport> Matching(
        IReadOnlyList<CapturedReport> reports, LevelCandidate candidate, byte?[] pattern) =>
        reports.Where(r => r.UsagePage == candidate.UsagePage && r.Usage == candidate.Usage && IsMatch(pattern, r.Data));

    private static LevelCandidate[] FindAt(CapturedReport[] kind, bool[] changing, int offset, int max, int level)
    {
        var equal = kind.Where(r => r.Data.Length > offset && PercentOf(r.Data[offset], max) == level).ToArray();
        if (equal.Sum(r => r.Times) < MinTimes)
        {
            return [];
        }

        var prefixes = equal.Select(r => r.Data.Take(offset).Select((b, i) => changing[i] ? null : (byte?)b).ToArray()).ToArray();
        var patterns = prefixes
            .Concat(prefixes.SelectMany((p, i) => prefixes.Skip(i + 1).Take(Neighbours).Select(other => Merge(p, other))))
            .Where(p => Wildcards(p) <= MaxWildcards)
            .DistinctBy(p => string.Join(' ', p))
            // The strictest patterns that explain the reports.
            .OrderBy(Wildcards);

        var accepted = new List<byte?[]>();
        var explained = new HashSet<CapturedReport>(ReferenceEqualityComparer.Instance);
        foreach (var pattern in patterns)
        {
            var more = equal.Where(r => !explained.Contains(r) && IsMatch(pattern, r.Data)).ToArray();
            if (more.Sum(r => r.Times) >= MinTimes && LevelOf(pattern) is not null)
            {
                accepted.Add(pattern);
                explained.UnionWith(more);
            }
        }

        if (accepted.Count > 1)
        {
            // The same level in reports that differ in little else, e.g. in a status byte.
            var all = accepted.Aggregate(Merge);
            if (Wildcards(all) <= MaxWildcards && LevelOf(all) is not null)
            {
                accepted = [all];
            }
        }

        return [.. accepted.Select(p => new LevelCandidate(kind[0].UsagePage, kind[0].Usage, p, max, LevelOf(p)!.Value))];

        int? LevelOf(byte?[] pattern) => LevelIn(kind.Where(r => IsMatch(pattern, r.Data)), offset, max, level);
    }

    /// <summary>
    /// Every report with the pattern has to agree. The level may only drop by one point, at the end: a byte that
    /// keeps changing or goes up is a counter.
    /// </summary>
    /// <returns>The last level, or null when the byte is something else.</returns>
    private static int? LevelIn(IEnumerable<CapturedReport> reports, int offset, int max, int level)
    {
        // The profile ignores 0, so it does not contradict it.
        var values = reports
            .Where(r => r.Data.Length > offset && r.Data[offset] != 0)
            .Select(r => (Percent: PercentOf(r.Data[offset], max), r.Times, r.First, r.Last))
            .ToLookup(r => r.Percent == level);
        if (values[true].Sum(r => r.Times) < MinTimes)
        {
            return null;
        }

        var last = values[true].Max(r => r.Last);
        return !values[false].Any() ? level
            : values[false].All(r => r.Percent == level - 1 && r.First > last) ? level - 1
            : null;
    }

    /// <summary>As <see cref="HidBatteryProfile.TryDecode"/> does it.</summary>
    private static int? PercentOf(byte raw, int max) =>
        raw >= 1 && raw <= max ? (int)Math.Round(raw * 100.0 / max, MidpointRounding.AwayFromZero) : null;

    private static bool[] ChangingBytes(CapturedReport[] kind) =>
    [
        .. Enumerable.Range(0, Math.Min(kind.Max(r => r.Data.Length), MaxOffset + 1))
            .Select(i => kind.Where(r => r.Data.Length > i).Select(r => r.Data[i]).Distinct().Count() > MaxFixedValues),
    ];

    private static byte?[] Merge(IReadOnlyList<byte?> a, IReadOnlyList<byte?> b) =>
        [.. a.Zip(b, (x, y) => x == y ? x : null)];

    private static int Wildcards(byte?[] pattern) => pattern.Count(b => b is null);

    private static bool IsMatch(byte?[] pattern, byte[] data)
    {
        if (data.Length <= pattern.Length)
        {
            return false;
        }

        for (var i = 0; i < pattern.Length; i++)
        {
            if (pattern[i] is { } expected && data[i] != expected)
            {
                return false;
            }
        }

        return true;
    }
}
