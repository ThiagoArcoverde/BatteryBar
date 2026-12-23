using System.IO.Compression;
using System.Runtime.InteropServices;
using BatteryBar.Core.Updates;

namespace BatteryBar.Core.Tests;

public class UpdatePackageTests
{
    private const string Name = "BatteryBar-win-x64.zip";
    private const string Url = "https://github.com/ThiagoArcoverde/BatteryBar/releases/download/v0.5.0/BatteryBar-win-x64.zip";
    private static readonly string Hash = string.Concat(Enumerable.Repeat("4d2DD4df", 8));

    [Theory]
    [InlineData(Architecture.X64, false, "BatteryBar-win-x64.zip")]
    [InlineData(Architecture.X64, true, "BatteryBar-win-x64-standalone.zip")]
    [InlineData(Architecture.Arm64, false, "BatteryBar-win-arm64.zip")]
    [InlineData(Architecture.Arm64, true, "BatteryBar-win-arm64-standalone.zip")]
    [InlineData(Architecture.X86, false, null)]
    public void Package_follows_the_architecture_and_flavor(Architecture architecture, bool selfContained, string? expected)
    {
        Assert.Equal(expected, UpdatePackage.NameFor(architecture, selfContained));
    }

    [Theory]
    [InlineData(Url, true)]
    [InlineData("http://github.com/ThiagoArcoverde/BatteryBar/releases/download/v0.5.0/BatteryBar-win-x64.zip", false)]
    [InlineData("https://github.com.example.org/ThiagoArcoverde/BatteryBar/releases/download/v0.5.0/BatteryBar-win-x64.zip", false)]
    [InlineData("https://github.com@example.org/ThiagoArcoverde/BatteryBar/releases/download/v0.5.0/BatteryBar-win-x64.zip", false)]
    [InlineData("https://github.com/Someone/BatteryBar/releases/download/v0.5.0/BatteryBar-win-x64.zip", false)]
    [InlineData("https://github.com/ThiagoArcoverde/BatteryBar/releases/download/v0.4.0/BatteryBar-win-x64.zip", false)]
    [InlineData("https://github.com/ThiagoArcoverde/BatteryBar/releases/download/v0.5.0/BatteryBar-win-arm64.zip", false)]
    [InlineData("", false)]
    public void Only_the_address_of_this_release_is_accepted(string url, bool accepted)
    {
        var release = new Release(new ReleaseVersion(0, 5, 0)) { Assets = [new ReleaseAsset(Name, url)] };

        Assert.Equal(accepted ? Url : null, UpdatePackage.Find(release, Name)?.Url);
    }

    [Fact]
    public void Missing_asset_is_not_found()
    {
        Assert.Null(UpdatePackage.Find(new Release(new ReleaseVersion(0, 5, 0)), Name));
    }

    [Theory]
    [InlineData("{0}  other.zip\r\n{1}  BatteryBar-win-x64.zip\r\n")]
    [InlineData("{1} *BatteryBar-win-x64.zip")]
    [InlineData("\n{1}\tBatteryBar-win-x64.zip\n\n{0}  BatteryBar-win-x64.zip.sig\n")]
    public void Finds_the_hash_of_the_file(string format)
    {
        var checksums = string.Format(format, new string('0', 64), Hash);

        Assert.Equal(Convert.FromHexString(Hash), UpdatePackage.FindHash(checksums, Name));
    }

    [Theory]
    [InlineData("")]
    [InlineData("{0}")]
    [InlineData("{0}  BatteryBar-win-x64-standalone.zip")]
    [InlineData("{0}00  BatteryBar-win-x64.zip")]
    [InlineData("abcd  BatteryBar-win-x64.zip")]
    [InlineData("zz{0}  BatteryBar-win-x64.zip")]
    [InlineData("{0}  BatteryBar-win-x64.zip\n{0}  BatteryBar-win-x64.zip")]
    public void Missing_malformed_or_ambiguous_hash_is_not_found(string format)
    {
        Assert.Null(UpdatePackage.FindHash(string.Format(format, Hash), Name));
    }

    [Fact]
    public async Task Extracts_only_the_executable()
    {
        using var zip = Zip(("../BatteryBar.exe", "evil"), ("sub/BatteryBar.exe", "evil"), ("BatteryBar.exe", "good"), ("x.dll", "evil"));
        using var output = new MemoryStream();

        await UpdatePackage.ExtractExecutableAsync(zip, output, CancellationToken.None);

        Assert.Equal("good"u8.ToArray(), output.ToArray());
    }

    public static TheoryData<MemoryStream> UnusablePackages => new()
    {
        Zip(),
        Zip(("sub/BatteryBar.exe", "x")),
        Zip(("BatteryBar.exe", "")),
        Zip(("BatteryBar.exe", "a"), ("BatteryBar.exe", "b")),
        new MemoryStream("not a zip"u8.ToArray()),
    };

    [Theory]
    [MemberData(nameof(UnusablePackages))]
    public async Task Package_without_one_executable_is_invalid(MemoryStream package)
    {
        await Assert.ThrowsAsync<InvalidDataException>(
            () => UpdatePackage.ExtractExecutableAsync(package, Stream.Null, CancellationToken.None));
    }

    internal static MemoryStream Zip(params (string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open());
                writer.Write(content);
            }
        }

        stream.Position = 0;
        return stream;
    }
}
