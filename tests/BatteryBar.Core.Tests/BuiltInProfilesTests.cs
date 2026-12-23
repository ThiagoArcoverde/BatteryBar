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

    // Frames built from the documented layout; the 0-100 scale was confirmed by a mouse owner.
    [Theory]
    [InlineData("03E5400148", 72, false)]
    [InlineData("0310400148", 72, false)]
    [InlineData("03E5400332", 50, true)]
    [InlineData("03E5400300", null, true)]
    [InlineData("03E5400264", 100, true)]
    public void Attack_shark_receiver_pushed_reports(string hex, int? percent, bool charging)
    {
        var profile = For(0x1D57, 0xFA60, 0x000A);

        Assert.True(profile.IsPassive);
        Assert.True(profile.TryDecode(Convert.FromHexString(hex), out var state));
        Assert.Equal(new HidBatteryState(percent, charging), state);
    }

    [Theory]
    [InlineData("03E5010000")] // false zero the receiver is reported to send
    [InlineData("0310100100")] // other event
    [InlineData("03E5400100")] // no level
    public void Attack_shark_other_reports_are_ignored(string hex)
    {
        Assert.False(For(0x1D57, 0xFA60, 0x000A).TryDecode(Convert.FromHexString(hex), out _));
    }

    [Theory]
    [InlineData(0xA8A5)]
    [InlineData(0xA8A4)]
    public void Ajazz_aj139_v2_sends_only_the_read_command(int vendorId)
    {
        var request = For(vendorId, 0x2255, 0xFF01, 0x10).BuildRequest(65)!;

        Assert.Equal(65, request.Length);
        Assert.Equal(Convert.FromHexString("005530A50B2E0101"), request[..8]);
        Assert.All(request[8..], b => Assert.Equal(0, b));
    }

    // Layout and levels (100%, 89%) from the protocol notes of the referenced projects, not from our own capture.
    [Theory]
    [InlineData("00AA30A5000A010100640000", 100, false)]
    [InlineData("00AA30A5000A010100590000", 89, false)]
    [InlineData("00AA30A5000A010100590100", 89, true)]
    [InlineData("00AA30A5000A010100000100", null, true)]
    public void Ajazz_aj139_v2_battery_answer(string hex, int? percent, bool charging)
    {
        Assert.True(For(0xA8A5, 0x2255, 0xFF01, 0x10).TryDecode(Convert.FromHexString(hex), out var state));
        Assert.Equal(new HidBatteryState(percent, charging), state);
    }

    [Theory]
    [InlineData("00AAFA002438010100D05000")] // pushed report: 80% placeholder after waking up
    [InlineData("00AA0EA5002F010100640000")] // answer to another command
    [InlineData("00AA30A5000A010100000000")] // no level
    public void Ajazz_aj139_v2_other_reports_are_ignored(string hex)
    {
        Assert.False(For(0xA8A5, 0x2255, 0xFF01, 0x10).TryDecode(Convert.FromHexString(hex), out _));
    }

    private static HidBatteryProfile PulsefireHaste => For(0x03F0, 0x028E, 0xFF00, 1);

    // The first answer is from the protocol notes of github.com/okms/haste-control, read from a real mouse, with the
    // report ID 00 prepended. The others change single bytes of it.
    [Theory]
    [InlineData("00510000094E000A1B00920F0204", 78, false)]
    [InlineData("00510000094E010A1B00920F0204", 78, true)]
    [InlineData("005100000964020A1B00920F0204", 100, true)]
    [InlineData("005100000901000A1B00920F0204", 1, false)]
    public void Pulsefire_haste_wireless_battery_answer(string hex, int percent, bool charging)
    {
        Assert.True(PulsefireHaste.TryDecode(Convert.FromHexString(hex), out var state));
        Assert.Equal(new HidBatteryState(percent, charging), state);
    }

    [Theory]
    [InlineData("0051000002ECAC0000000000")] // "no data"
    [InlineData("00FF03000001000000000000")] // pushed when the mouse wakes up
    [InlineData("004600000101000000000000")] // answer to another command
    [InlineData("005100000900000A1B00920F")] // no level
    public void Pulsefire_haste_wireless_other_reports_are_ignored(string hex) =>
        Assert.False(PulsefireHaste.TryDecode(Convert.FromHexString(hex), out _));

    [Theory]
    [InlineData(0x028E)] // receiver
    [InlineData(0x048E)] // cable
    public void Pulsefire_haste_wireless_sends_only_the_read_command(int productId)
    {
        var request = For(0x03F0, productId, 0xFF00, 1).BuildRequest(65)!;

        Assert.Equal(65, request.Length);
        Assert.Equal(0x51, request[1]);
        Assert.All(request.Where((_, i) => i != 1), b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(0x0001, 0x0002)]
    [InlineData(0x0001, 0x0006)]
    [InlineData(0x000C, 0x0001)]
    public void Pulsefire_haste_wireless_ignores_the_other_collections(int usagePage, int usage) =>
        Assert.DoesNotContain(All, p => p.Matches(0x03F0, 0x028E, usagePage, usage));

    private static HidBatteryProfile WirelessReceiver249A => For(0x249A, 0x5C2F, 0x0001, 0x0000);

    // Captured on 249A:5C2F (github.com/Uwith/inphic-mouse-macos, docs/STATUS.md), with the report ID 00 prepended.
    // The other frames change single bytes of it.
    private static byte[] CapturedInphicAnswer() =>
        Convert.FromHexString(
            "001000010B4D39303984011101005601" + "00000000000000000000000000000000DD");

    [Fact]
    public void Wireless_receiver_captured_answer()
    {
        Assert.True(WirelessReceiver249A.TryDecode(CapturedInphicAnswer(), out var state));
        Assert.Equal(new HidBatteryState(86, false), state);
    }

    [Fact]
    public void Wireless_receiver_charging()
    {
        var report = CapturedInphicAnswer();
        report[13] = 0x01;

        Assert.True(WirelessReceiver249A.TryDecode(report, out var state));
        Assert.Equal(new HidBatteryState(86, true), state);
    }

    [Theory]
    [InlineData(15, 0x00)] // mouse offline
    [InlineData(14, 0x00)] // no level
    [InlineData(1, 0x11)] // answer to another command
    public void Wireless_receiver_other_answers_give_no_reading(int offset, byte value)
    {
        var report = CapturedInphicAnswer();
        report[offset] = value;

        Assert.False(WirelessReceiver249A.TryDecode(report, out _));
    }

    [Fact]
    public void Wireless_receiver_sends_only_the_read_command()
    {
        var request = WirelessReceiver249A.BuildRequest(33)!;

        Assert.Equal(33, request.Length);
        Assert.Equal(Convert.FromHexString("00100001"), request[..4]);
        Assert.All(request[4..], b => Assert.Equal(0, b));
    }

    [Theory]
    [InlineData(0x0001, 0x0002)]
    [InlineData(0x0001, 0x0006)]
    [InlineData(0x000C, 0x0001)]
    public void Wireless_receiver_ignores_the_other_collections(int usagePage, int usage)
    {
        Assert.DoesNotContain(All, p => p.Matches(0x249A, 0x5C2F, usagePage, usage));
    }
}
