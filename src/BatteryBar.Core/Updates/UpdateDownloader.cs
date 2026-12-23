using System.Security.Cryptography;
using System.Text;

namespace BatteryBar.Core.Updates;

public enum UpdateFailure
{
    Download,
    /// <summary>The package does not match its published hash, or holds no usable executable.</summary>
    Verification,
    /// <summary>The executable could not be replaced; nothing changed.</summary>
    Replace,
    /// <summary>The new version did not report that it is running; the previous one is back in place.</summary>
    Start,
    /// <summary>As <see cref="Start"/>, but the previous executable could not be put back.</summary>
    Restore,
}

public sealed class UpdateException(UpdateFailure failure, Exception? inner = null)
    : Exception($"Update failed: {failure}.", inner)
{
    public UpdateFailure Failure { get; } = failure;
}

/// <summary>Downloads one release and leaves a verified executable in a folder.</summary>
public sealed class UpdateDownloader(IReleaseSource source)
{
    private const long MaxChecksumsBytes = 64 * 1024;
    private const long MaxPackageBytes = 256L * 1024 * 1024;

    /// <returns>The path of the new executable.</returns>
    /// <exception cref="UpdateException">With <see cref="UpdateFailure.Download"/> or <see cref="UpdateFailure.Verification"/>.</exception>
    public async Task<string> DownloadAsync(
        ReleaseVersion version, string packageName, string directory, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        try
        {
            var release = await source.GetAsync(version, cancellationToken);
            if (release?.Version != version ||
                UpdatePackage.Find(release, packageName) is not { } package ||
                UpdatePackage.Find(release, UpdatePackage.ChecksumsName) is not { } checksums)
            {
                throw new UpdateException(UpdateFailure.Download);
            }

            using var checksumsContent = new MemoryStream();
            await source.DownloadAsync(checksums.Url, checksumsContent, MaxChecksumsBytes, progress: null, cancellationToken);
            var expected = UpdatePackage.FindHash(Encoding.UTF8.GetString(checksumsContent.ToArray()), packageName)
                ?? throw new UpdateException(UpdateFailure.Verification);

            var executable = Path.Combine(directory, UpdatePackage.ExecutableName);
            await using var zip = new FileStream(Path.Combine(directory, "package.zip"), FileMode.CreateNew, FileAccess.ReadWrite);
            await source.DownloadAsync(package.Url, zip, MaxPackageBytes, progress, cancellationToken);

            zip.Position = 0;
            var actual = await SHA256.HashDataAsync(zip, cancellationToken);
            if (!actual.AsSpan().SequenceEqual(expected))
            {
                throw new UpdateException(UpdateFailure.Verification);
            }

            zip.Position = 0;
            await using var output = new FileStream(executable, FileMode.CreateNew, FileAccess.Write);
            await UpdatePackage.ExtractExecutableAsync(zip, output, cancellationToken);
            return executable;
        }
        catch (InvalidDataException ex)
        {
            throw new UpdateException(UpdateFailure.Verification, ex);
        }
        catch (Exception ex) when (ex is ReleaseSourceException or IOException or UnauthorizedAccessException)
        {
            throw new UpdateException(UpdateFailure.Download, ex);
        }
    }
}
