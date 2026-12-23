using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

/// <summary>Finds the level in the reports the DELUX and Attack Shark receivers send, without their built-in profiles.</summary>
public class LevelSearchTests
{
    private const int Page = 0x000A;

    private static readonly ConnectedDevice Mouse =
        new(0x1D57, 0xFA65, "2.4G 8K HS Receiver", DeviceKind.Mouse, []);

    private static IReadOnlyList<CapturedReport> Capture(params string[] reports) => Capture(Page, reports);

    private static IReadOnlyList<CapturedReport> Capture(int page, IEnumerable<string> reports)
    {
        var captured = new CapturedReports();
        foreach (var report in reports)
        {
            captured.Add(page, 0, Convert.FromHexString(report.Replace(" ", "")));
        }

        return captured.ToArray();
    }

    /// <summary>The level reports among everything else a mouse may send: movement, a counter and other events.</summary>
    private static IReadOnlyList<CapturedReport> WithNoise(params string[] levelReports)
    {
        var random = new Random(31);
        var captured = new CapturedReports();
        for (var i = 0; i < 3000; i++)
        {
            var movement = new byte[8];
            random.NextBytes(movement);
            movement[0] = 0x02;
            captured.Add(Page, 0, movement);
            captured.Add(0xFF00, 1, [0x04, 0x10, (byte)i, (byte)(i >> 8), 0x00]);
            if (i % 500 == 0)
            {
                captured.Add(Page, 0, [0x03, 0x30, 0x10, 0x01, (byte)(i / 500)]);
                captured.Add(Page, 0, [0x03, 0xE5, 0x01, 0x00, 0x00]);
            }

            if (i % 1000 == 999)
            {
                captured.Add(Page, 0, Convert.FromHexString(levelReports[i / 1000 % levelReports.Length]));
            }
        }

        return captured.ToArray();
    }

    private static HidBatteryProfile ProfileOf(LevelCandidate candidate, ConnectedDevice? device = null)
    {
        var content = HidProfileFile.Parse(candidate.ToProfileJson(device ?? Mouse));
        Assert.Null(content.Problem);
        return Assert.Single(content.Profiles);
    }

    [Theory]
    [InlineData("0330400113", 19, "0330400112", 18)] // DELUX, captured
    [InlineData("03E5400148", 72, "03E5400132", 50)] // Attack Shark
    [InlineData("0310400148", 72, "0310400132", 50)]
    public void Finds_the_level_in_known_reports(string report, int level, string later, int laterLevel)
    {
        var candidate = Assert.Single(LevelSearch.Find(WithNoise(report), level), c => c.Max == 100);

        Assert.Equal((Page, 4, level), (candidate.UsagePage, candidate.Offset, candidate.Percent));
        var profile = ProfileOf(candidate);
        Assert.True(profile.IsPassive);
        Assert.True(profile.Matches(0x1D57, 0xFA65, Page, 0));
        Assert.True(profile.TryDecode(Convert.FromHexString(later), out var state));
        Assert.Equal(new HidBatteryState(laterLevel, null), state);
        Assert.False(profile.TryDecode(Convert.FromHexString("0330100105"), out _));
    }

    [Theory]
    [InlineData(20)]
    [InlineData(18)]
    [InlineData(1)]
    public void Another_level_than_the_one_sent_is_not_found(int level) =>
        Assert.DoesNotContain(LevelSearch.Find(Capture("0330400113", "0330400113", "0330400113"), level), c => c.Offset == 4);

    [Fact]
    public void One_report_is_not_enough()
    {
        Assert.Empty(LevelSearch.Find(Capture("0330400113"), 19));
        Assert.Empty(LevelSearch.Find(Capture("0330400113", "0530400113"), 19));
        Assert.Empty(LevelSearch.Find([], 19));
    }

    [Fact]
    public void Nothing_is_found_in_noise_alone()
    {
        var noise = WithNoise("0330400300"); // charging, without a level

        // Bytes that never change (10, 30 and 40 in hex) are found at their own value. No search can tell those from a
        // battery at a single level, which is why a detected profile starts as being tested.
        int[] constants = [0x10, 0x30, 0x40];
        foreach (var level in Enumerable.Range(11, 90).Except(constants))
        {
            Assert.DoesNotContain(LevelSearch.Find(noise, level), c => c.Max == 100);
        }
    }

    [Fact]
    public void Byte_that_goes_up_or_jumps_is_not_the_level()
    {
        Assert.Empty(LevelSearch.Find(Capture("050113", "050113", "050114"), 19));
        Assert.Empty(LevelSearch.Find(Capture("050113", "050113", "050110"), 19));
        Assert.Empty(LevelSearch.Find(Capture("050112", "050113", "050113"), 19));
    }

    [Fact]
    public void Level_may_drop_by_one_while_listening()
    {
        var candidate = Assert.Single(LevelSearch.Find(Capture("0330400113", "0330400113", "0330400112"), 19), c => c.Max == 100);

        Assert.Equal((4, 18), (candidate.Offset, candidate.Percent));
    }

    [Fact]
    public void Zero_is_what_a_device_sends_without_knowing_its_level() =>
        Assert.Equal(4, Assert.Single(LevelSearch.Find(Capture("0330400100", "0330400113", "0330400113"), 19), c => c.Max == 100).Offset);

    [Fact]
    public void Counter_and_checksum_before_the_level_become_wildcards()
    {
        var candidate = Assert.Single(LevelSearch.Find(
            Capture("05 01 A0 40 2A", "05 02 A7 40 2A", "05 03 B1 40 2A", "05 04 A0 41 07"), 42));

        Assert.Equal("05 ?? ?? 40", candidate.Match);
    }

    [Fact]
    public void Equal_level_with_two_status_values_is_one_candidate()
    {
        var candidate = Assert.Single(LevelSearch.Find(
            Capture("033040012A", "033040012A", "033040032A", "033040032A"), 42));

        Assert.Equal("03 30 40 ??", candidate.Match);
    }

    [Theory]
    [InlineData("6B", 42, 255)]
    [InlineData("07", 70, 10)]
    [InlineData("03", 75, 4)]
    public void Knows_the_other_scales(string raw, int level, int max)
    {
        var candidate = Assert.Single(LevelSearch.Find(Capture($"0540{raw}", $"0540{raw}"), level));

        Assert.Equal((2, max), (candidate.Offset, candidate.Max));
        Assert.True(ProfileOf(candidate).TryDecode(Convert.FromHexString($"0540{raw}"), out var state));
        Assert.Equal(level, state.Percent);
    }

    [Fact]
    public void Usual_scale_comes_first() =>
        Assert.Equal([100, 10], LevelSearch.Find(Capture("054605", "054605", "060746", "060746", "070107", "070107"), 70)
            .Select(c => c.Max).Distinct());

    [Fact]
    public void Profile_file_is_named_after_the_device()
    {
        var candidate = new LevelCandidate(0xFF00, 1, [0x05, null, 0x40], 100, 42);

        var profile = ProfileOf(candidate, new ConnectedDevice(0x1234, 0x00AB, "Fone \"São\" 2", DeviceKind.Headset, []));

        Assert.Equal(("Fone \"São\" 2", DeviceKind.Headset), (profile.Name, profile.Kind));
        Assert.Equal(("05 ?? 40", 3, 1), (profile.Response.Match, profile.Response.BatteryOffset, profile.Response.BatteryMin));
        Assert.DoesNotContain("kind", candidate.ToProfileJson(Mouse with { Kind = DeviceKind.Unknown }));
    }

    [Fact]
    public void Several_candidates_are_only_told_apart_by_another_level()
    {
        var detection = new BatteryDetection();

        // The second byte is a setting that happens to be 42 too.
        Assert.Equal(DetectionResult.Several, detection.Observe(42, Capture("052A012A", "052A012A")));
        Assert.Null(detection.Found);
        Assert.Equal(42, detection.AmbiguousAt);
        Assert.Throws<ArgumentException>(() => detection.Observe(42, Capture("052A012A", "052A012A")));
        Assert.Equal(DetectionResult.None, detection.Observe(40, []));
        Assert.Null(detection.Found);

        Assert.Equal(DetectionResult.One, detection.Observe(40, Capture("052A0128", "052A0128")));
        Assert.Equal((3, 40), (detection.Found!.Offset, detection.Found.Percent));
        Assert.Null(detection.AmbiguousAt);
    }

    [Fact]
    public void Byte_that_did_not_follow_the_first_level_is_not_accepted_at_the_second()
    {
        var detection = new BatteryDetection();
        detection.Observe(42, Capture("052A2A07", "052A2A07"));

        Assert.Equal(DetectionResult.None, detection.Observe(40, Capture("052A2A28", "052A2A28")));
        Assert.Null(detection.Found);
        // Starts over instead of staying stuck with the wrong candidates.
        Assert.Null(detection.AmbiguousAt);
    }

    [Fact]
    public void Same_level_sent_twice_in_a_report_ends_after_the_second_level()
    {
        var detection = new BatteryDetection();
        detection.Observe(42, Capture("052A2A", "052A2A"));

        Assert.Equal(DetectionResult.One, detection.Observe(41, Capture("052929", "052929")));
        Assert.Equal(1, detection.Found!.Offset);
    }

    [Fact]
    public void Bytes_that_changed_with_the_level_become_wildcards()
    {
        var detection = new BatteryDetection();
        detection.Observe(42, Capture("050E2A", "050E2A", "062A", "062A"));

        Assert.Equal(DetectionResult.One, detection.Observe(35, Capture("050D23", "050D23", "062A", "062A")));
        Assert.Equal("05 ??", detection.Found!.Match);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(101)]
    public void Level_out_of_range_is_refused(int level) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => LevelSearch.Find([], level));

    [Fact]
    public void Capture_counts_repeated_reports_and_is_limited()
    {
        var captured = new CapturedReports();
        captured.Add(1, 0, []);
        for (var i = 0; i < 5000; i++)
        {
            captured.Add(1, 0, [0x02, (byte)i, (byte)(i >> 8)]);
        }

        // Another kind of report still gets in.
        captured.Add(1, 0, [0x03, 0x01]);
        captured.Add(1, 0, [0x03, 0x01]);

        var reports = captured.ToArray();
        Assert.Equal(5002, captured.Total);
        Assert.True(reports.Count < 1000);
        Assert.Equal((2, 5000, 5001), (reports[^1].Times, reports[^1].First, reports[^1].Last));
    }
}
