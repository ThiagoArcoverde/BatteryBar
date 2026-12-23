using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryBar.Core.Updates;

/// <summary>Where releases come from. Constants on purpose: nothing may point the app at another feed.</summary>
public static class ReleaseFeed
{
    public const string RepositoryUrl = "https://github.com/ThiagoArcoverde/BatteryBar";
    public const string LatestReleaseUrl = "https://api.github.com/repos/ThiagoArcoverde/BatteryBar/releases/latest";
}

public sealed record Release(ReleaseVersion Version)
{
    /// <summary>Built from the version instead of read from the answer: the app opens this address.</summary>
    public static string PageUrl(ReleaseVersion version) => $"{ReleaseFeed.RepositoryUrl}/releases/tag/{Tag(version)}";

    /// <summary>Parses GitHub's release JSON. Null when it is a draft or a pre-release.</summary>
    /// <exception cref="FormatException">The answer is not a release of this app.</exception>
    public static Release? Parse(string json)
    {
        Payload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<Payload>(json);
        }
        catch (JsonException ex)
        {
            throw new FormatException("The release is not valid JSON.", ex);
        }

        if (payload is { Draft: true } or { Prerelease: true })
        {
            return null;
        }

        // Comparing with the canonical tag rejects spellings such as "v01.2.3", whose addresses could not be rebuilt.
        if (payload?.TagName is not ['v', .. var text] ||
            !ReleaseVersion.TryParse(text, out var version) ||
            payload.TagName != Tag(version))
        {
            throw new FormatException("The release tag is not a version.");
        }

        return new Release(version);
    }

    private static string Tag(ReleaseVersion version) => $"v{version}";

    private sealed record Payload(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease);
}

/// <summary>Port: the published releases.</summary>
public interface IReleaseSource
{
    /// <summary>The latest stable release, or null when there is none.</summary>
    /// <exception cref="ReleaseSourceException">Offline, rate limited, timed out or not understood.</exception>
    Task<Release?> GetLatestAsync(CancellationToken cancellationToken);
}

public sealed class ReleaseSourceException(string message, Exception? inner = null) : Exception(message, inner);
