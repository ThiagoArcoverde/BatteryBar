using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

/// <summary>Built-in profiles decoded against reports captured from real devices.</summary>
public class BuiltInProfilesTests
{
    private static IReadOnlyList<HidBatteryProfile> All { get; } = Directory
        .GetFiles(Path.Combine(AppContext.BaseDirectory, "profiles"), "*.json")
        .SelectMany(f => HidBatteryProfile.ParseJson(File.ReadAllText(f)))
        .ToArray();

    private static HidBatteryProfile For(int vid, int pid, int usagePage, int usage = 0) =>
        All.Single(p => p.Matches(vid, pid, usagePage, usage));

    [Fact]
    public void All_profiles_parse_and_have_usable_patterns()
    {
        Assert.NotEmpty(All);
        foreach (var profile in All)
        {
            _ = profile.BuildRequest(64);
            _ = profile.TryDecode(new byte[64], out _);
        }
    }

    [Fact]
    public void Mchose_v9_pro_request_and_captured_answer()
    {
        var profile = For(0x291D, 0x385D, 0xFF90, 1);

        Assert.Equal(new byte[] { 0x55, 0x65, 0x01, 0x00 }, profile.BuildRequest(64)![..4]);
        Assert.True(profile.TryDecode(Convert.FromHexString("55651E02000000"), out var state));
        Assert.Equal(new HidBatteryState(30, false), state);
    }

    [Fact]
    public void Mchose_asleep_is_ignored()
    {
        Assert.False(For(0x291D, 0x385D, 0xFF90, 1).TryDecode(Convert.FromHexString("5565001A"), out _));
    }

    [Theory]
    [InlineData("0330400113", 19, false)]
    [InlineData("0330400112", 18, false)]
    [InlineData("0330400300", null, true)]
    [InlineData("0330400200", 100, true)]
    public void Delux_receiver_pushed_reports(string hex, int? percent, bool charging)
    {
        var profile = For(0x1D57, 0xFA65, 0x000A);

        Assert.True(profile.IsPassive);
        Assert.True(profile.TryDecode(Convert.FromHexString(hex), out var state));
        Assert.Equal(new HidBatteryState(percent, charging), state);
    }

    [Fact]
    public void Delux_other_events_are_ignored()
    {
        Assert.False(For(0x1D57, 0xFA65, 0x000A).TryDecode(Convert.FromHexString("0330100100"), out _));
    }
}
