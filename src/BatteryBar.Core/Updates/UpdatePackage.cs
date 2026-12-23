using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Security.Cryptography;

namespace BatteryBar.Core.Updates;

/// <summary>The files of a release: how the release workflow names them and what they contain.</summary>
public static class UpdatePackage
{
    public const string ChecksumsName = "SHA256SUMS.txt";
    public const string ExecutableName = "BatteryBar.exe";
    public const long MaxExecutableBytes = 512L * 1024 * 1024;

    /// <summary>The zip for this architecture and flavor, or null when releases have none.</summary>
    public static string? NameFor(Architecture architecture, bool selfContained)
    {
        var suffix = selfContained ? "-standalone" : "";
        return architecture switch
        {
            Architecture.X64 => $"BatteryBar-win-x64{suffix}.zip",
            Architecture.Arm64 => $"BatteryBar-win-arm64{suffix}.zip",
            _ => null,
        };
    }

    /// <summary>
    /// The asset with this name, only at the address where GitHub serves this repository's releases: an answer that
    /// points anywhere else is treated as if the asset were missing.
    /// </summary>
    public static ReleaseAsset? Find(Release release, string name)
    {
        var expected = new ReleaseAsset(
            name, $"{ReleaseFeed.RepositoryUrl}/releases/download/{Release.Tag(release.Version)}/{name}");
        return release.Assets.Contains(expected) ? expected : null;
    }

    /// <summary>The hash of a file in <c>sha256sum</c> format, or null when it is not listed exactly once.</summary>
    public static byte[]? FindHash(string checksums, string name)
    {
        var hashes = checksums.Split('\n')
            .Select(line => line.Trim().Split([' ', '\t'], 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            // sha256sum marks files read in binary mode with an asterisk.
            .Where(parts => parts.Length == 2 && parts[1].TrimStart('*') == name)
            .Select(parts => parts[0])
            .ToArray();

        return hashes is [{ Length: SHA256.HashSizeInBytes * 2 } hash] && hash.All(char.IsAsciiHexDigit)
            ? Convert.FromHexString(hash)
            : null;
    }

    /// <summary>Copies only the executable out of the zip; no path in the archive is ever used as a file name.</summary>
    /// <exception cref="InvalidDataException">Not a zip, or the executable is missing, repeated or too large.</exception>
    public static async Task ExtractExecutableAsync(Stream package, Stream destination, CancellationToken cancellationToken)
    {
        using var archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        var entries = archive.Entries.Where(e => e.FullName == ExecutableName).ToArray();
        if (entries is not [{ Length: > 0 and <= MaxExecutableBytes } entry])
        {
            throw new InvalidDataException($"The package has no usable {ExecutableName}.");
        }

        await using var content = entry.Open();
        await content.CopyToAsync(destination, cancellationToken);
    }
}
