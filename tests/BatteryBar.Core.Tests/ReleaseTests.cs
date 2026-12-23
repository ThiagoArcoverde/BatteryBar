using BatteryBar.Core.Updates;

namespace BatteryBar.Core.Tests;

public class ReleaseTests
{
    [Fact]
    public void Reads_the_version_from_the_tag()
    {
        var release = Release.Parse("""{"tag_name":"v0.5.0","draft":false,"prerelease":false,"body":"notes","assets":[]}""");

        Assert.Equal(new ReleaseVersion(0, 5, 0), release?.Version);
    }

    [Theory]
    [InlineData("""{"tag_name":"v0.5.0","draft":true}""")]
    [InlineData("""{"tag_name":"v0.5.0-rc.1","prerelease":true}""")]
    public void Ignores_drafts_and_prereleases(string json)
    {
        Assert.Null(Release.Parse(json));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("<html>")]
    [InlineData("{}")]
    [InlineData("""{"tag_name":"v0.5.0","dra""")]
    [InlineData("""{"tag_name":5}""")]
    [InlineData("""{"tag_name":null}""")]
    [InlineData("""{"tag_name":"nightly"}""")]
    [InlineData("""{"tag_name":"0.5.0"}""")]
    [InlineData("""{"tag_name":"v0.5"}""")]
    [InlineData("""{"tag_name":"v0.05.0"}""")]
    [InlineData("""{"tag_name":"v0.5.0+build"}""")]
    [InlineData("""{"tag_name":"v0.5.0-rc.1"}""")]
    [InlineData("""{"message":"API rate limit exceeded"}""")]
    public void Malformed_answers_are_format_errors(string json)
    {
        Assert.Throws<FormatException>(() => Release.Parse(json));
    }

    [Fact]
    public void Page_address_is_built_from_the_version()
    {
        Assert.Equal(
            "https://github.com/ThiagoArcoverde/BatteryBar/releases/tag/v0.5.0",
            Release.PageUrl(new ReleaseVersion(0, 5, 0)));
    }
}
