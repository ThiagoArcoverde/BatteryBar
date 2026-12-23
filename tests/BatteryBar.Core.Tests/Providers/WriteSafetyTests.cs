using BatteryBar.Core.Hid;
using BatteryBar.Core.Providers;

namespace BatteryBar.Core.Tests.Providers;

/// <summary>Nothing may be sent to a device we do not know: a stray report can change or damage it.</summary>
public class WriteSafetyTests
{
    private static readonly HidBatteryProfile[] Profiles =
    [
        new()
        {
            VendorId = "1234",
            ProductIds = ["0001"],
            UsagePage = "FF00",
            Usage = "0001",
            Request = new HidRequest { Data = "05 01" },
            Response = new HidResponse { BatteryOffset = 1 },
            TimeoutMs = 1,
        },
        new()
        {
            VendorId = "1234",
            ProductIds = ["0002"],
            Response = new HidResponse { BatteryOffset = 1 },
        },
    ];

    private static FakeHidDevice Device(int vendorId, int productId, int usagePage, int usage, int feature = 64) =>
        FakeHidDevice.Create(vendorId, productId, usagePage, usage, input: 64, output: 64, feature: feature);

    [Fact]
    public async Task Only_known_collections_are_written_to()
    {
        FakeHidDevice[] known =
        [
            Device(0x1234, 0x0001, 0xFF00, 1),
            Device(0x046D, 0xC52B, 0xFF00, 2),
            Device(0x1532, 0x007D, 0x0001, 2, RazerReport.FeatureLength),
        ];
        var passive = Device(0x1234, 0x0002, 0x000A, 1);
        FakeHidDevice[] unknown =
        [
            Device(0x9999, 0x0001, 0xFF00, 1), // other vendor
            Device(0x9999, 0x0002, 0xFF00, 2, RazerReport.FeatureLength),
            Device(0x1234, 0x0003, 0xFF00, 1), // other product of a vendor with a profile
            Device(0x1234, 0x0001, 0xFF01, 1), // other collections of a device with a profile
            Device(0x1234, 0x0001, 0xFF00, 2),
            Device(0x046D, 0xC52B, 0x0001, 2), // Logitech, but not HID++
            Device(0x046D, 0xC52B, 0xFF43, 2),
            Device(0x046D, 0xC52C, 0xFF00, 1), // no long reports
            Device(0x1532, 0x007D, 0x000C, 1), // Razer, but not the control report
        ];
        var hid = new FakeHid([.. unknown, passive, .. known]);
        var time = new ManualTime();
        foreach (var device in hid.Devices)
        {
            // Nobody answers: let the Logitech requests time out.
            device.OnWrite = _ => time.Advance(TimeSpan.FromSeconds(1));
        }

        using var profiles = new ProfileHidBatteryProvider(() => Profiles, hid, time);
        IBatteryProvider[] providers =
            [profiles, new LogitechBatteryProvider(hid, time), new RazerBatteryProvider(hid, time, _ => { })];
        foreach (var provider in providers)
        {
            await provider.ReadAsync(CancellationToken.None);
        }

        await Eventually.True(() => passive.Opened.Count == 1);

        // The known ones were asked, so the check below is not passing for lack of traffic.
        Assert.All(known, d => Assert.NotEmpty(d.Written.Concat(d.FeaturesSet)));
        Assert.All(unknown, d => Assert.Empty(d.Opened));
        Assert.Equal([HidAccess.Listen], passive.Opened);
        Assert.Empty(passive.Written.Concat(passive.FeaturesSet));
    }

    [Fact]
    public async Task Without_profiles_the_profile_provider_opens_nothing()
    {
        var device = Device(0x1234, 0x0001, 0xFF00, 1);
        using var provider = new ProfileHidBatteryProvider(() => [], new FakeHid(device));

        Assert.Empty(await provider.ReadAsync(CancellationToken.None));
        Assert.Empty(device.Opened);
    }
}
