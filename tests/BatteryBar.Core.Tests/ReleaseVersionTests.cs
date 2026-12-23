using BatteryBar.Core.Updates;

namespace BatteryBar.Core.Tests;

public class ReleaseVersionTests
{
    [Theory]
    [InlineData("0.4.0", 0, 4, 0)]
    [InlineData("0.4.0+43b29b9c0ffee", 0, 4, 0)]
    [InlineData("10.20.30", 10, 20, 30)]
    public void Parses_release_and_informational_versions(string text, int major, int minor, int patch)
    {
        Assert.True(ReleaseVersion.TryParse(text, out var version));
        Assert.Equal(new ReleaseVersion(major, minor, patch), version);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("v0.4.0")]
    [InlineData("0.4")]
    [InlineData("0.4.0.1")]
    [InlineData("0.5.0-rc.1")]
    [InlineData("0.-4.0")]
    [InlineData("0. 4.0")]
    [InlineData("0.4.99999999999")]
    [InlineData("nightly")]
    public void Rejects_anything_else(string? text)
    {
        Assert.False(ReleaseVersion.TryParse(text, out _));
    }

    [Theory]
    [InlineData("0.4.1", "0.4.0")]
    [InlineData("0.10.0", "0.9.9")]
    [InlineData("1.0.0", "0.99.99")]
    public void Compares_numerically(string newer, string older)
    {
        Assert.True(ReleaseVersion.TryParse(newer, out var a) && ReleaseVersion.TryParse(older, out var b) && a > b && b < a);
    }
}
