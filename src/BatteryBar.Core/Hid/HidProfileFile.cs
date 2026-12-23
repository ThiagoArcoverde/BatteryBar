using System.Text.Json;
using System.Text.RegularExpressions;

namespace BatteryBar.Core.Hid;

public enum ProfileProblemKind
{
    /// <summary>The file could not be read, or is far larger than a profile.</summary>
    Unreadable,

    /// <summary>The text is not JSON.</summary>
    NotJson,

    /// <summary>JSON, but without any profile in it.</summary>
    Empty,

    /// <summary>A required field is absent.</summary>
    Missing,

    /// <summary>A field has a value that cannot work.</summary>
    Invalid,
}

/// <param name="Field">Name as written in the file, e.g. <c>response.batteryOffset</c>. Empty when the problem is the whole file.</param>
public sealed record ProfileProblem(ProfileProblemKind Kind, string Field = "");

/// <summary>A profile file that was read and checked. Holds either profiles or a problem.</summary>
public sealed record ProfileFileContent(IReadOnlyList<HidBatteryProfile> Profiles, ProfileProblem? Problem = null);

/// <summary>
/// Checks a profile file completely before it is used. <see cref="HidBatteryProfile"/> only parses its hex values
/// when it meets a device, and one that fails there would take the other profiles down with it.
/// </summary>
public static partial class HidProfileFile
{
    /// <summary>Real profiles have a few hundred characters.</summary>
    public const int MaxLength = 256 * 1024;

    private const int MaxTimeoutMs = 60_000;

    public static ProfileFileContent Parse(string text)
    {
        if (text.Length > MaxLength)
        {
            return Failed(new ProfileProblem(ProfileProblemKind.Unreadable));
        }

        IReadOnlyList<HidBatteryProfile> profiles;
        try
        {
            if (FindMissing(text) is { } missing)
            {
                return Failed(missing);
            }

            profiles = HidBatteryProfile.ParseJson(text);
        }
        catch (JsonException ex)
        {
            // Well-formed JSON with a value of the wrong type has a path; "$" alone says nothing useful.
            var field = FieldName(ex.Path);
            return Failed(field.Length == 0
                ? new ProfileProblem(ProfileProblemKind.NotJson)
                : new ProfileProblem(ProfileProblemKind.Invalid, field));
        }

        if (profiles.Count == 0)
        {
            return Failed(new ProfileProblem(ProfileProblemKind.Empty));
        }

        return profiles.Select(FindInvalid).FirstOrDefault(field => field is not null) is { } invalid
            ? Failed(new ProfileProblem(ProfileProblemKind.Invalid, invalid))
            : new ProfileFileContent(profiles);
    }

    private static ProfileFileContent Failed(ProfileProblem problem) => new([], problem);

    private static ProfileProblem? FindMissing(string text)
    {
        using var document = JsonDocument.Parse(text, new JsonDocumentOptions
        {
            CommentHandling = JsonCommentHandling.Skip,
            AllowTrailingCommas = true,
        });

        var root = document.RootElement;
        JsonElement[] items = root.ValueKind == JsonValueKind.Array ? [.. root.EnumerateArray()] : [root];
        foreach (var item in items)
        {
            if (item.ValueKind != JsonValueKind.Object)
            {
                return new ProfileProblem(ProfileProblemKind.Empty);
            }

            string[] required = ["vendorId", "productIds", "response", "response.batteryOffset"];
            if (Find(item, "request") is not null)
            {
                required = [.. required, "request.data"];
            }

            if (required.FirstOrDefault(path => Find(item, path) is null) is { } missing)
            {
                return new ProfileProblem(ProfileProblemKind.Missing, missing);
            }
        }

        return null;
    }

    private static JsonElement? Find(JsonElement element, string path)
    {
        foreach (var name in path.Split('.'))
        {
            if (element.ValueKind != JsonValueKind.Object)
            {
                // The wrong type is reported when the profile is deserialized.
                return element;
            }

            var match = element.EnumerateObject()
                .Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind != JsonValueKind.Null)
                .Select(p => (JsonElement?)p.Value)
                .LastOrDefault();
            if (match is not { } value)
            {
                return null;
            }

            element = value;
        }

        return element;
    }

    /// <returns>The first field with a value that cannot work, or null.</returns>
    private static string? FindInvalid(HidBatteryProfile profile)
    {
        var response = profile.Response;
        (string Field, bool Valid)[] checks =
        [
            ("vendorId", IsNumber(profile.VendorId, 1, 0xFFFF)),
            ("productIds", profile.ProductIds.Count > 0 && profile.ProductIds.All(p => IsNumber(p, 0, 0xFFFF))),
            ("kind", Enum.IsDefined(profile.Kind)),
            ("usagePage", profile.UsagePage is null || IsNumber(profile.UsagePage, 0, 0xFFFF)),
            ("usage", profile.Usage is null || IsNumber(profile.Usage, 0, 0xFFFF)),
            ("request.type", profile.Request is null or { Type: HidReportKind.Output or HidReportKind.Feature }),
            ("request.data", profile.Request is null || IsBytes(profile.Request.Data)),
            ("response.type", response.Type is HidReportKind.Input or HidReportKind.Feature),
            ("response.match", string.IsNullOrWhiteSpace(response.Match) || IsBytes(response.Match, wildcards: true)),
            // Index 0 is the report ID, never a level.
            ("response.batteryOffset", response.BatteryOffset is >= 1 and <= ushort.MaxValue),
            ("response.batteryMax", response.BatteryMax is >= 1 and <= byte.MaxValue),
            ("response.batteryMin", response.BatteryMin >= 0 && response.BatteryMin <= response.BatteryMax),
            ("response.statusOffset", response.StatusOffset is null or (>= 0 and <= ushort.MaxValue)),
            ("response.chargingStatus", AreStatuses(response.ChargingStatus)),
            ("response.fullStatus", AreStatuses(response.FullStatus)),
            ("response.ignoreStatus", AreStatuses(response.IgnoreStatus)),
            ("timeoutMs", profile.TimeoutMs is >= 1 and <= MaxTimeoutMs),
            ("maxAgeSeconds", profile.MaxAgeSeconds >= 1),
        ];

        return checks.FirstOrDefault(c => !c.Valid).Field;
    }

    private static bool AreStatuses(IReadOnlyList<string>? values) =>
        values is not null && values.All(v => IsNumber(v, 0, byte.MaxValue));

    private static bool IsNumber(string? text, int min, int max)
    {
        var match = Number().Match(text ?? "");
        return match.Success && Convert.ToInt32(match.Groups[1].Value, 16) is var value && value >= min && value <= max;
    }

    private static bool IsBytes(string text, bool wildcards = false)
    {
        // The parser skips separators, but a letter such as the x of 0x06 would shift every byte after it.
        var pattern = wildcards ? BytesWithWildcards() : Bytes();
        return pattern.IsMatch(text);
    }

    /// <summary>"$[0].response.batteryOffset" to "response.batteryOffset".</summary>
    private static string FieldName(string? path) => Index().Replace(path ?? "", "").TrimStart('$').TrimStart('.');

    [GeneratedRegex(@"^\s*(?:0[xX])?([0-9A-Fa-f]{1,6})\s*$")]
    private static partial Regex Number();

    [GeneratedRegex(@"^[^0-9A-Za-z?]*(?:[0-9A-Fa-f]{2}[^0-9A-Za-z?]*)+$", RegexOptions.NonBacktracking)]
    private static partial Regex Bytes();

    [GeneratedRegex(@"^[^0-9A-Za-z?]*(?:(?:[0-9A-Fa-f]{2}|\?\?)[^0-9A-Za-z?]*)+$", RegexOptions.NonBacktracking)]
    private static partial Regex BytesWithWildcards();

    [GeneratedRegex(@"\[\d+\]")]
    private static partial Regex Index();
}
