using BatteryBar.Core.Hid;
using BatteryBar.Core.Providers;

namespace BatteryBar.Core.Tests.Providers;

public class ProfileHidBatteryProviderTests
{
    private const int Vid = 0x1234;
    private const int Pid = 0x5678;
    private const string Id = "usb:1234:5678";

    // Long enough to never expire in a test that gets its answer.
    private const int NoTimeout = 60_000;

    private readonly ManualTime _time = new();

    private static HidBatteryProfile InputProfile(int timeoutMs = NoTimeout) => new()
    {
        Name = "Test mouse",
        Kind = DeviceKind.Mouse,
        VendorId = "1234",
        ProductIds = ["5678"],
        UsagePage = "FF00",
        Request = new HidRequest { Data = "05 01" },
        Response = new HidResponse { Match = "05 02", BatteryOffset = 2, StatusOffset = 3, ChargingStatus = ["01"] },
        TimeoutMs = timeoutMs,
    };

    private static HidBatteryProfile FeatureProfile() => InputProfile() with
    {
        Request = new HidRequest { Type = HidReportKind.Feature, Data = "07 01" },
        Response = new HidResponse { Type = HidReportKind.Feature, Match = "07", BatteryOffset = 2 },
    };

    private static HidBatteryProfile PassiveProfile() => InputProfile() with { Request = null, MaxAgeSeconds = 60 };

    private static FakeHidDevice Device(string path = "a") =>
        FakeHidDevice.Create(Vid, Pid, 0xFF00, product: "Dongle", input: 8, output: 16, feature: 10, path: path);

    private ProfileHidBatteryProvider Provider(HidBatteryProfile profile, params FakeHidDevice[] devices) =>
        new(() => [profile], new FakeHid(devices), _time);

    private static Task<IReadOnlyList<BatteryReading>> Read(ProfileHidBatteryProvider provider) =>
        provider.ReadAsync(CancellationToken.None);

    [Fact]
    public async Task Asks_and_decodes_the_answer()
    {
        var device = Device();
        device.OnWrite = _ => device.Push(5, 2, 80, 1, 0, 0, 0, 0);

        var reading = Assert.Single(await Read(Provider(InputProfile(), device)));

        Assert.Equal(new BatteryReading(Id, "Test mouse", 80, "HID profile", _time.GetLocalNow(), true, DeviceKind.Mouse), reading);
        byte[] request = [5, 1, .. new byte[14]];
        Assert.Equal(request, Assert.Single(device.Written));
        Assert.Equal([HidAccess.Exchange], device.Opened);
        Assert.Equal(0, device.OpenChannels);
    }

    [Fact]
    public async Task Is_already_reading_when_the_request_goes_out()
    {
        var device = Device();
        device.OnWrite = _ => device.Push(5, 2, 80, 0);

        await Read(Provider(InputProfile(), device));

        Assert.Equal(["read", "write"], device.Log);
    }

    [Fact]
    public async Task Skips_unrelated_reports()
    {
        var device = Device();
        device.OnWrite = _ =>
        {
            device.Push(5, 9, 11, 0);
            device.Push(1, 0);
            device.Push(5, 2, 42, 0);
        };

        Assert.Equal(42, Assert.Single(await Read(Provider(InputProfile(), device))).Percent);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Gives_up_after_the_timeout(bool unrelatedTraffic)
    {
        var device = Device();
        if (unrelatedTraffic)
        {
            device.OnWrite = _ => device.Push(5, 9, 11, 0);
        }

        Assert.Empty(await Read(Provider(InputProfile(timeoutMs: 50), device)));
        Assert.Single(device.Written);
        Assert.Equal(0, device.OpenChannels);
    }

    [Fact]
    public async Task Request_that_is_never_accepted_does_not_stop_the_other_devices()
    {
        var stuck = Device("a");
        stuck.WritesHang = true;
        var device = Device("b");
        device.OnWrite = _ => device.Push(5, 2, 80, 0);

        Assert.Equal(80, Assert.Single(await Read(Provider(InputProfile(timeoutMs: 50), stuck, device))).Percent);
        Assert.Equal(0, stuck.OpenChannels);
    }

    [Fact]
    public async Task Cancelling_the_refresh_is_still_reported_to_the_caller()
    {
        var device = Device();
        device.WritesHang = true;
        using var stop = new CancellationTokenSource(50);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => Provider(InputProfile(), device).ReadAsync(stop.Token));
    }

    [Fact]
    public async Task Collection_that_cannot_be_opened_falls_back_to_the_next_one()
    {
        var refused = Device("a");
        refused.CanOpen = false;
        var device = Device("b");
        device.OnWrite = _ => device.Push(5, 2, 80, 0);

        Assert.Single(await Read(Provider(InputProfile(), refused, device)));
        Assert.Empty(refused.Log);
    }

    [Fact]
    public async Task Device_that_answered_is_not_asked_on_its_other_collections()
    {
        var first = Device("a");
        first.OnWrite = _ => first.Push(5, 2, 80, 0);
        var second = Device("b");

        Assert.Single(await Read(Provider(InputProfile(), first, second)));
        Assert.Empty(second.Opened);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Unplugged_device_gives_no_reading_and_is_asked_again(bool failsOnWrite)
    {
        var device = Device();
        var provider = Provider(InputProfile(), device);
        device.OnWrite = _ =>
        {
            device.Unplug();
            if (failsOnWrite)
            {
                throw new IOException();
            }
        };
        Assert.Empty(await Read(provider));
        Assert.Equal(0, device.OpenChannels);

        device.OnWrite = _ => device.Push(5, 2, 80, 0);
        Assert.Single(await Read(provider));
    }

    [Fact]
    public async Task Feature_profile_uses_only_feature_reports()
    {
        var device = Device();
        byte? asked = null;
        device.OnGetFeature = report =>
        {
            asked = report[0];
            report[2] = 55;
            return report.Length == 10;
        };

        Assert.Equal(55, Assert.Single(await Read(Provider(FeatureProfile(), device))).Percent);
        Assert.Equal((byte)7, asked);
        Assert.Equal([HidAccess.Control], device.Opened);
        Assert.Equal(["set-feature", "get-feature"], device.Log);
        byte[] request = [7, 1, .. new byte[8]];
        Assert.Equal(request, Assert.Single(device.FeaturesSet));
    }

    [Fact]
    public async Task Output_request_can_be_answered_by_a_feature_report()
    {
        var device = Device();
        device.OnGetFeature = report => (report[2] = 55) == 55;
        var profile = FeatureProfile() with { Request = new HidRequest { Data = "05 01" } };

        Assert.Equal(55, Assert.Single(await Read(Provider(profile, device))).Percent);
        Assert.Equal([HidAccess.Control], device.Opened);
        Assert.Equal(["write", "get-feature"], device.Log);
    }

    [Fact]
    public async Task Refused_feature_request_ends_the_query_without_waiting()
    {
        var device = Device();
        device.OnSetFeature = _ => false;
        var profile = InputProfile() with { Request = new HidRequest { Type = HidReportKind.Feature, Data = "07 01" } };

        Assert.Empty(await Read(Provider(profile, device)));
        Assert.Equal(["read", "set-feature"], device.Log);
        Assert.Equal(0, device.OpenChannels);
    }

    [Fact]
    public async Task Refused_feature_answer_gives_no_reading()
    {
        var device = Device();
        device.OnGetFeature = _ => false;

        Assert.Empty(await Read(Provider(FeatureProfile(), device)));
    }

    [Fact]
    public async Task Pushed_report_raises_the_event_and_expires()
    {
        var device = Device();
        using var provider = Provider(PassiveProfile(), device);
        var changes = 0;
        provider.PushedReadingChanged += (_, _) => Interlocked.Increment(ref changes);

        Assert.Empty(await Read(provider));
        await Eventually.True(() => device.OpenChannels == 1);
        device.Push(5, 9, 11, 0);
        device.Push(5, 2, 70, 0);
        await Eventually.True(() => Volatile.Read(ref changes) == 1);

        Assert.Equal(70, Assert.Single(await Read(provider)).Percent);
        _time.Advance(TimeSpan.FromSeconds(60));
        Assert.Single(await Read(provider));
        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Empty(await Read(provider));

        // One listener for all those polls, and it never asked for write access.
        Assert.Equal([HidAccess.Listen], device.Opened);
    }

    [Fact]
    public async Task Event_is_raised_only_when_level_or_charging_changes()
    {
        var device = Device();
        using var provider = Provider(PassiveProfile(), device);
        var changes = 0;
        provider.PushedReadingChanged += (_, _) => Interlocked.Increment(ref changes);
        await Read(provider);
        await Eventually.True(() => device.OpenChannels == 1);

        device.Push(5, 2, 70, 0);
        device.Push(5, 2, 70, 0);
        device.Push(5, 2, 70, 1);
        device.Push(5, 2, 71, 1);
        device.Push(5, 2, 71, 1);
        // The listener asks for the sixth report once it has handled the five above.
        await Eventually.True(() => device.Log.Count == 6);

        Assert.Equal(3, Volatile.Read(ref changes));
    }

    [Fact]
    public async Task Listener_that_ended_is_restarted_by_a_later_poll()
    {
        var device = Device();
        using var provider = Provider(PassiveProfile(), device);
        await Read(provider);
        await Eventually.True(() => device.OpenChannels == 1);

        device.Unplug();
        await Eventually.True(() =>
        {
            Assert.True(Read(provider).IsCompletedSuccessfully);
            return device.Opened.Count == 2;
        });

        Assert.All(device.Opened, access => Assert.Equal(HidAccess.Listen, access));
    }

    [Fact]
    public async Task Dispose_stops_listening()
    {
        var device = Device();
        var provider = Provider(PassiveProfile(), device);
        await Read(provider);
        await Eventually.True(() => device.OpenChannels == 1);

        provider.Dispose();

        await Eventually.True(() => device.OpenChannels == 0);
    }
    [Fact]
    public async Task Other_profile_for_a_listened_device_starts_over()
    {
        var device = Device();
        HidBatteryProfile[] profiles = [PassiveProfile()];
        using var provider = new ProfileHidBatteryProvider(() => profiles, new FakeHid(device), _time);
        await Read(provider);
        await Eventually.True(() => device.OpenChannels == 1);
        device.Push(5, 2, 70, 0);
        await Eventually.True(() => Read(provider).Result.Count == 1);

        profiles = [PassiveProfile() with { Response = new HidResponse { Match = "05 02", BatteryOffset = 3 } }];

        Assert.Empty(await Read(provider));
        await Eventually.True(() => device.Opened.Count == 2 && device.OpenChannels == 1);
        device.Push(5, 2, 70, 33);
        await Eventually.True(() => Read(provider).Result.Count == 1);
        Assert.Equal(33, (await Read(provider))[0].Percent);
    }

    [Fact]
    public async Task Same_profile_instance_keeps_listening_when_others_change()
    {
        var device = Device();
        var profile = PassiveProfile();
        HidBatteryProfile[] profiles = [profile];
        using var provider = new ProfileHidBatteryProvider(() => profiles, new FakeHid(device), _time);
        await Read(provider);
        await Eventually.True(() => device.OpenChannels == 1);
        device.Push(5, 2, 70, 0);
        await Eventually.True(() => Read(provider).Result.Count == 1);

        profiles = [InputProfile() with { VendorId = "9999" }, profile];

        Assert.Equal(70, Assert.Single(await Read(provider)).Percent);
        Assert.Single(device.Opened);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Removed_profile_stops_listening_and_hides_the_device(bool connected)
    {
        var device = Device();
        var hid = new FakeHid(device);
        HidBatteryProfile[] profiles = [PassiveProfile()];
        using var provider = new ProfileHidBatteryProvider(() => profiles, hid, _time);
        await Read(provider);
        await Eventually.True(() => device.OpenChannels == 1);
        device.Push(5, 2, 70, 0);
        await Eventually.True(() => Read(provider).Result.Count == 1);

        if (!connected)
        {
            hid.Devices.Clear();
        }

        profiles = [];

        Assert.Empty(await Read(provider));
        if (connected)
        {
            await Eventually.True(() => device.OpenChannels == 0);
        }
    }

    [Fact]
    public async Task Level_known_from_another_profile_is_not_reused()
    {
        var device = Device();
        HidBatteryProfile[] profiles = [InputProfile()];
        using var provider = new ProfileHidBatteryProvider(() => profiles, new FakeHid(device), _time);
        device.OnWrite = _ => device.Push(5, 2, 80, 0);
        Assert.Single(await Read(provider));

        // Charging without a level: only the last known one could fill it in.
        device.OnWrite = _ => device.Push(5, 2, 200, 1);
        Assert.Equal(80, Assert.Single(await Read(provider)).Percent);
        profiles = [InputProfile()];
        Assert.Empty(await Read(provider));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Collection_that_cannot_give_the_answer_is_left_alone(bool feature)
    {
        var device = FakeHidDevice.Create(Vid, Pid, 0xFF00, output: 16);
        using var provider = Provider(feature ? FeatureProfile() : InputProfile(), device);

        Assert.Empty(await Read(provider));
        Assert.Empty(device.Opened);
    }

    [Fact]
    public async Task Collection_without_input_reports_is_not_listened_to()
    {
        var device = FakeHidDevice.Create(Vid, Pid, 0xFF00, output: 16);
        using var provider = Provider(PassiveProfile(), device);

        Assert.Empty(await Read(provider));
        await Task.Delay(50);
        Assert.Empty(device.Opened);
    }
}
