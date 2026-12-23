using System.Text.Json;
using System.Text.Json.Serialization;

namespace BatteryBar.Core.Updates;

/// <summary>Where releases come from. Constants on purpose: nothing may point the app at another feed.</summary>
public static class ReleaseFeed
{
    public const string RepositoryUrl = "https://github.com/ThiagoArcoverde/BatteryBar";
    public const string LatestReleaseUrl = "https://api.github.com/repos/ThiagoArcoverde/BatteryBar/releases/latest";

    public static string ReleaseUrl(ReleaseVersion version) =>
        $"https://api.github.com/repos/ThiagoArcoverde/BatteryBar/releases/tags/{Release.Tag(version)}";
}

public sealed record ReleaseAsset(string Name, string Url);

public sealed record Release(ReleaseVersion Version)
{
    public IReadOnlyList<ReleaseAsset> Assets { get; init; } = [];

    public static string Tag(ReleaseVersion version) => $"v{version}";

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

        return new Release(version)
        {
            Assets = (payload.Assets ?? [])
                .Where(a => a is { Name: not null, Url: not null })
                .Select(a => new ReleaseAsset(a!.Name!, a.Url!))
                .ToArray(),
        };
    }

    private sealed record Payload(
        [property: JsonPropertyName("tag_name")] string? TagName,
        [property: JsonPropertyName("draft")] bool Draft,
        [property: JsonPropertyName("prerelease")] bool Prerelease,
        [property: JsonPropertyName("assets")] IReadOnlyList<PayloadAsset?>? Assets);

    private sealed record PayloadAsset(
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("browser_download_url")] string? Url);
}

/// <summary>Port: the published releases.</summary>
public interface IReleaseSource
{
    /// <summary>The latest stable release, or null when there is none.</summary>
    /// <exception cref="ReleaseSourceException">Offline, rate limited, timed out or not understood.</exception>
    Task<Release?> GetLatestAsync(CancellationToken cancellationToken);

    /// <summary>One release by version, or null when it is a draft or a pre-release.</summary>
    /// <exception cref="ReleaseSourceException">As above, or the release was withdrawn.</exception>
    Task<Release?> GetAsync(ReleaseVersion version, CancellationToken cancellationToken);

    /// <param name="progress">Receives the fraction done, from 0 to 1, when the size is known.</param>
    /// <exception cref="ReleaseSourceException">As above, or the file is larger than <paramref name="maxBytes"/>.</exception>
    Task DownloadAsync(
        string url, Stream destination, long maxBytes, IProgress<double>? progress, CancellationToken cancellationToken);
}

public sealed class ReleaseSourceException(string message, Exception? inner = null) : Exception(message, inner);
