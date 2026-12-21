using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

public class HidBatteryProfileTests
{
    private const string Json = """
        // comments and trailing commas are allowed so contributors can annotate profiles
        [
          {
            "name": "Example Headset",
            "vendorId": "0x1234",
            "productIds": ["0x5678", "ABCD"],
            "usagePage": "0xFF00",
            "request": { "type": "output", "data": "06 B0" },
            "response": {
              "type": "input", "match": "06 ?? B0", "batteryOffset": 3, "batteryMin": 1,
              "statusOffset": 4, "chargingStatus": ["03"], "fullStatus": ["04"], "ignoreStatus": ["1A"],
            },
          },
        ]
        """;

    private static HidBatteryProfile Profile => HidBatteryProfile.ParseJson(Json).Single();

    [Fact]
    public void Parses_array_with_comments_and_enums()
    {
        var profile = Profile;

        Assert.Equal("Example Headset", profile.Name);
        Assert.Equal(HidReportKind.Output, profile.Request!.Type);
        Assert.Equal(HidReportKind.Input, profile.Response.Type);
        Assert.False(profile.IsPassive);
    }

    [Fact]
    public void Parses_single_passive_object()
    {
        var single = HidBatteryProfile.ParseJson("""{ "vendorId": "1", "productIds": ["2"], "response": { "batteryOffset": 1 } }""");

        Assert.True(Assert.Single(single).IsPassive);
    }

    [Theory]
    [InlineData(0x1234, 0x5678, 0xFF00, 1, true)]
    [InlineData(0x1234, 0xABCD, 0xFF00, 7, true)]
    [InlineData(0x1234, 0x5678, 0x0001, 1, false)]
    [InlineData(0x9999, 0x5678, 0xFF00, 1, false)]
    public void Matches_vendor_product_and_usage_page(int vid, int pid, int page, int usage, bool expected)
    {
        Assert.Equal(expected, Profile.Matches(vid, pid, page, usage));
    }

    [Fact]
    public void Builds_request_padded_to_report_length()
    {
        Assert.Equal(new byte[] { 0x06, 0xB0, 0, 0, 0, 0, 0, 0 }, Profile.BuildRequest(8));
    }

    [Theory]
    [InlineData(new byte[] { 0x06, 0x99, 0xB0, 73, 0x02 }, 73, false)]
    [InlineData(new byte[] { 0x06, 0x00, 0xB0, 40, 0x03 }, 40, true)]
    [InlineData(new byte[] { 0x06, 0x00, 0xB0, 97, 0x04 }, 100, true)]
    public void Decodes_level_and_status(byte[] report, int percent, bool charging)
    {
        Assert.True(Profile.TryDecode(report, out var state));
        Assert.Equal(new HidBatteryState(percent, charging), state);
    }

    [Fact]
    public void Charging_without_level_decodes_with_unknown_percent()
    {
        Assert.True(Profile.TryDecode([0x06, 0x00, 0xB0, 0, 0x03], out var state));
        Assert.Equal(new HidBatteryState(null, true), state);
    }

    [Theory]
    [InlineData(new byte[] { 0x06, 0x00, 0xB1, 50, 2 })]
    [InlineData(new byte[] { 0x06, 0x00 })]
    [InlineData(new byte[] { 0x06, 0x00, 0xB0, 0xFF, 2 })]
    [InlineData(new byte[] { 0x06, 0x00, 0xB0, 0, 2 })]
    [InlineData(new byte[] { 0x06, 0x00, 0xB0, 50, 0x1A })]
    public void Rejects_other_short_out_of_range_and_ignored_reports(byte[] report)
    {
        Assert.False(Profile.TryDecode(report, out _));
    }

    [Fact]
    public void Scales_by_battery_max()
    {
        var profile = Profile with { Response = Profile.Response with { BatteryMax = 4, StatusOffset = null } };

        Assert.True(profile.TryDecode([0x06, 0, 0xB0, 3], out var state));
        Assert.Equal(new HidBatteryState(75, null), state);
    }

    [Theory]
    [InlineData("06 ff 0A", new byte[] { 0x06, 0xFF, 0x0A })]
    [InlineData("06-FF-0A", new byte[] { 0x06, 0xFF, 0x0A })]
    [InlineData("", new byte[0])]
    public void Parses_hex_bytes(string hex, byte[] expected)
    {
        Assert.Equal(expected, HexBytes.Parse(hex));
    }
}
