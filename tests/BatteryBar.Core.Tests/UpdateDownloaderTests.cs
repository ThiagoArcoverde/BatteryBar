using System.Security.Cryptography;
using System.Text;
using BatteryBar.Core.Updates;

namespace BatteryBar.Core.Tests;

public sealed class UpdateDownloaderTests : IDisposable
{
    private const string Package = "BatteryBar-win-x64.zip";
    private const string BaseUrl = "https://github.com/ThiagoArcoverde/BatteryBar/releases/download/v0.5.0/";
    private static readonly ReleaseVersion Version = new(0, 5, 0);

    private readonly string _directory = Directory.CreateTempSubdirectory("batterybar-tests-").FullName;
    private readonly byte[] _zip = UpdatePackageTests.Zip(("BatteryBar.exe", "new version")).ToArray();
    private readonly FakeSource _source = new();

    public UpdateDownloaderTests()
    {
        _source.Release = new Release(Version)
        {
            Assets = [new ReleaseAsset(Package, BaseUrl + Package), new ReleaseAsset("SHA256SUMS.txt", BaseUrl + "SHA256SUMS.txt")],
        };
        _source.Files[BaseUrl + Package] = _zip;
        _source.Files[BaseUrl + "SHA256SUMS.txt"] = Checksums(_zip);
    }

    public void Dispose() => Directory.Delete(_directory, recursive: true);

    private static byte[] Checksums(byte[] content) =>
        Encoding.ASCII.GetBytes($"{Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant()}  {Package}\r\n");

    private Task<string> DownloadAsync() =>
        new UpdateDownloader(_source).DownloadAsync(Version, Package, _directory, progress: null, CancellationToken.None);

    private async Task AssertFailsAsync(UpdateFailure expected)
    {
        Assert.Equal(expected, (await Assert.ThrowsAsync<UpdateException>(DownloadAsync)).Failure);
        Assert.False(File.Exists(Path.Combine(_directory, "BatteryBar.exe")));
    }

    [Fact]
    public async Task Verified_package_leaves_the_executable_in_the_folder()
    {
        var path = await DownloadAsync();

        Assert.Equal(Path.Combine(_directory, "BatteryBar.exe"), path);
        Assert.Equal("new version", await File.ReadAllTextAsync(path));
    }

    [Fact]
    public async Task Package_with_another_hash_is_not_extracted()
    {
        _source.Files[BaseUrl + "SHA256SUMS.txt"] = Checksums([1, 2, 3]);

        await AssertFailsAsync(UpdateFailure.Verification);
    }

    [Fact]
    public async Task Package_not_listed_in_the_checksums_is_not_extracted()
    {
        _source.Files[BaseUrl + "SHA256SUMS.txt"] = [];

        await AssertFailsAsync(UpdateFailure.Verification);
    }

    [Fact]
    public async Task Release_without_the_package_or_the_checksums_is_a_download_failure()
    {
        var assets = _source.Release!.Assets;
        foreach (var asset in assets)
        {
            _source.Release = _source.Release with { Assets = [asset] };
            await AssertFailsAsync(UpdateFailure.Download);
        }
    }

    [Fact]
    public async Task Withdrawn_or_different_release_is_a_download_failure()
    {
        _source.Release = _source.Release! with { Version = new ReleaseVersion(0, 6, 0) };
        await AssertFailsAsync(UpdateFailure.Download);

        _source.Release = null;
        await AssertFailsAsync(UpdateFailure.Download);
    }

    [Fact]
    public async Task Interrupted_download_is_a_download_failure()
    {
        _source.Files.Remove(BaseUrl + Package);

        await AssertFailsAsync(UpdateFailure.Download);
    }

    private sealed class FakeSource : IReleaseSource
    {
        public Release? Release { get; set; }
        public Dictionary<string, byte[]> Files { get; } = new();

        public Task<Release?> GetLatestAsync(CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<Release?> GetAsync(ReleaseVersion version, CancellationToken cancellationToken) => Task.FromResult(Release);

        public async Task DownloadAsync(
            string url, Stream destination, long maxBytes, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            if (!Files.TryGetValue(url, out var content) || content.Length > maxBytes)
            {
                throw new ReleaseSourceException("connection lost");
            }

            await destination.WriteAsync(content, cancellationToken);
        }
    }
}
