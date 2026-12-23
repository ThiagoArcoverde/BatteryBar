using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

public class ConnectedDeviceTests
{
    internal static HidCollection Collection(
        int vendorId, int productId, int usagePage = 0xFF00, int usage = 1, string product = "", string path = "", bool bluetooth = false) =>
        new($"{path}{vendorId}:{productId}:{usagePage}:{usage}", "if0", vendorId, productId, product, usagePage, usage, 8, 16, 0, bluetooth);

    private static BatteryReading Reading(string id) => new(id, "x", 50, "HID profile", DateTimeOffset.UnixEpoch);

    [Fact]
    public void One_device_for_all_its_collections()
    {
        var device = Assert.Single(ConnectedDevice.From([
            Collection(0x249A, 0x5C2F, 1, 2),
            Collection(0x249A, 0x5C2F, 1, 6, "Wireless-Receiver"),
            Collection(0x249A, 0x5C2F, 0xFF01),
        ]));

        Assert.Equal(("Wireless-Receiver", "249A:5C2F", "usb:249a:5c2f", 3),
            (device.Name, device.UsbId, device.Id, device.Collections.Count));
    }

    [Fact]
    public void Nameless_device_shows_its_usb_id() =>
        Assert.Equal("USB 0001:0002", Assert.Single(ConnectedDevice.From([Collection(1, 2, product: " \0 ")])).Name);

    [Theory]
    [InlineData("Mix 87-I", new[] { 6 }, DeviceKind.Keyboard)]
    [InlineData("Receiver", new[] { 2, 6 }, DeviceKind.Unknown)] // a mouse receiver, usually
    [InlineData("Wireless Headset", new[] { 6 }, DeviceKind.Headset)]
    [InlineData("Receiver", new int[0], DeviceKind.Unknown)]
    public void Guesses_the_kind_only_when_it_is_clear(string product, int[] usages, DeviceKind expected)
    {
        var device = Assert.Single(ConnectedDevice.From(
            [Collection(1, 2, product: product), .. usages.Select(u => Collection(1, 2, 1, u, product))]));

        Assert.Equal(expected, device.Kind);
    }

    [Fact]
    public void Bluetooth_devices_are_left_out() =>
        Assert.Empty(ConnectedDevice.From([Collection(1, 2, bluetooth: true)]));

    [Fact]
    public void Recognized_kinds_come_first_and_then_by_name() =>
        Assert.Equal(["Keyboard Z", "Adapter", "Lamp"], ConnectedDevice.From([
            Collection(1, 1, product: "Lamp"),
            Collection(1, 2, product: "Keyboard Z"),
            Collection(1, 3, product: "Adapter"),
        ]).Select(d => d.Name));

    [Theory]
    [InlineData("usb:046d:c52b", true)]
    [InlineData("usb:046d:c52b:1", true)] // a device behind a receiver
    [InlineData("usb:046d:c52", false)]
    [InlineData("usb:046d:c52b1", false)]
    [InlineData("bt:046d", false)]
    public void Has_a_reading_under_its_own_id_or_a_numbered_one(string readingId, bool expected) =>
        Assert.Equal(expected, ConnectedDevice.From([Collection(0x046D, 0xC52B)])[0].HasReading([Reading(readingId)]));
}

public class ReplugDetectorTests
{
    private static readonly HidCollection[] Keyboard = [ConnectedDeviceTests.Collection(1, 1, 1, 6, "Keyboard")];
    private static readonly HidCollection[] Receiver =
        [ConnectedDeviceTests.Collection(2, 2, 1, 2, "Receiver"), ConnectedDeviceTests.Collection(2, 2, 0xFF00, 1, "Receiver")];

    private static ReplugStage Observe(ReplugDetector detector, int times, params HidCollection[] connected)
    {
        for (var i = 1; i < times; i++)
        {
            detector.Observe(connected);
        }

        return detector.Observe(connected);
    }

    [Fact]
    public void Finds_the_device_that_went_away_and_came_back()
    {
        var detector = new ReplugDetector([.. Keyboard, .. Receiver]);

        Assert.Equal(ReplugStage.Waiting, Observe(detector, 10, [.. Keyboard, .. Receiver]));
        Assert.Equal(ReplugStage.Unplugged, Observe(detector, 10, Keyboard));
        Assert.Equal(ReplugStage.Found, Observe(detector, 3, [.. Keyboard, .. Receiver]));
        Assert.Equal("Receiver", Assert.Single(detector.Found).Name);
    }

    [Fact]
    public void Finds_a_device_that_was_not_plugged_in_at_first()
    {
        var detector = new ReplugDetector(Keyboard);

        Assert.Equal(ReplugStage.Found, Observe(detector, 3, [.. Keyboard, .. Receiver]));
        Assert.Equal("Receiver", Assert.Single(detector.Found).Name);
    }

    [Fact]
    public void Waits_until_all_its_collections_are_back()
    {
        var detector = new ReplugDetector([.. Keyboard, .. Receiver]);
        Observe(detector, 1, Keyboard);

        Assert.Equal(ReplugStage.Unplugged, Observe(detector, 10, [.. Keyboard, Receiver[0]]));
        Assert.Equal(ReplugStage.Found, Observe(detector, 3, [.. Keyboard, .. Receiver]));
    }

    [Fact]
    public void Another_usb_port_is_the_same_device()
    {
        var detector = new ReplugDetector(Receiver);
        Observe(detector, 1);

        Assert.Equal(ReplugStage.Found, Observe(detector, 3, [.. Receiver.Select(c => c with { Path = "port2" + c.Path })]));
    }

    [Fact]
    public void Tells_two_equal_receivers_apart_from_one()
    {
        var both = Receiver.Concat(Receiver.Select(c => c with { Path = "second" + c.Path })).ToArray();
        var detector = new ReplugDetector(both);

        Assert.Equal(ReplugStage.Unplugged, Observe(detector, 5, Receiver));
        Assert.Equal(ReplugStage.Found, Observe(detector, 3, both));
        Assert.Single(detector.Found);
    }

    [Fact]
    public void Reports_everything_that_was_on_a_hub()
    {
        var detector = new ReplugDetector([.. Keyboard, .. Receiver]);
        Observe(detector, 2);
        Observe(detector, 2, Keyboard);

        Assert.Equal(ReplugStage.Found, Observe(detector, 3, [.. Keyboard, .. Receiver]));
        Assert.Equal(2, detector.Found.Count);
    }

    [Fact]
    public void Device_that_only_goes_away_is_not_found()
    {
        var detector = new ReplugDetector([.. Keyboard, .. Receiver]);

        Assert.Equal(ReplugStage.Unplugged, Observe(detector, 50, Keyboard));
        Assert.Empty(detector.Found);
    }
}

public class SupportRequestTests
{
    private static ConnectedDevice Device(int collections = 1, string product = "Wireless-Receiver") => ConnectedDevice.From(
        Enumerable.Range(1, collections).Select(i => ConnectedDeviceTests.Collection(0x249A, 0x5C2F, 0xFF00, i, product, path: @"\\?\hid#SECRET-SERIAL")))[0];

    private static SupportRequest Create(ConnectedDevice device, string? model = "Ajazz AJ199", bool hasProfile = false) =>
        SupportRequest.For(device, model, hasProfile, "0.7.0", "Windows 10.0.26300");

    [Fact]
    public void Describes_the_device()
    {
        var request = Create(Device());

        Assert.Equal("Support device: Ajazz AJ199 (249A:5C2F)", request.Title);
        Assert.Equal("""
            **Device:** Ajazz AJ199
            **Shown as:** Wireless-Receiver
            **USB ID:** 249A:5C2F
            **BatteryBar:** 0.7.0, Windows 10.0.26300

            ```
            usage page/usage: in, out, feature bytes
            FF00/0001: 8, 16, 0
            ```

            """.ReplaceLineEndings("\n"), request.Body);
    }

    [Fact]
    public void Never_has_the_device_path() => Assert.DoesNotContain("SECRET", Create(Device()).ToString());

    [Theory]
    [InlineData(null)]
    [InlineData("  ")]
    public void Uses_the_product_name_when_the_model_is_unknown(string? model)
    {
        var request = Create(Device(), model);

        Assert.Equal("Support device: Wireless-Receiver (249A:5C2F)", request.Title);
        Assert.Contains("(brand and model)", request.Body);
    }

    [Fact]
    public void Says_when_a_profile_gives_no_reading() =>
        Assert.Contains("a profile matches this device", Create(Device(), hasProfile: true).Body);

    [Fact]
    public void Names_cannot_change_the_layout_or_mention_people()
    {
        var request = Create(Device(product: "```\n@someone <b>"), "a\n# b [x](http://y)");

        Assert.Contains("**Shown as:** someone b\n", request.Body);
        Assert.Contains("**Device:** a b xhttp://y\n", request.Body);
        Assert.Equal(2, request.Body.Split("```").Length - 1);
    }

    [Fact]
    public void Link_opens_the_new_issue_page_filled_in()
    {
        var link = new Uri(Create(Device(), "Tecla & Cia? 100%").Link!);

        Assert.StartsWith("https://github.com/ThiagoArcoverde/BatteryBar/issues/new?title=", link.AbsoluteUri);
        Assert.Contains("Tecla%20%26%20Cia%3F%20100%25", link.AbsoluteUri);
        Assert.Equal(2, link.Query.Split('&').Length);
    }

    [Fact]
    public void A_common_receiver_fits_in_the_link() => Assert.NotNull(Create(Device(12)).Link);

    [Fact]
    public void No_link_when_it_is_too_long() => Assert.Null(Create(Device(60)).Link);

    [Fact]
    public void Captured_reports_are_only_included_when_shared()
    {
        var captured = new CapturedReports();
        captured.Add(0x000A, 0, [0x03, 0x30, 0x40, 0x01, 0x13]);
        captured.Add(0x000A, 0, [0x03, 0x30, 0x40, 0x01, 0x13]);
        var shared = new SharedReports(19, captured.ToArray());

        Assert.DoesNotContain("03 30 40", Create(Device()).Body);
        var body = SupportRequest.For(Device(), null, false, "0.8.0", "Windows", shared).Body;

        Assert.Contains("**Level in the vendor software:** 19%\n", body);
        Assert.Contains("000A/0000: 2 x 03 30 40 01 13\n", body);
    }

    [Fact]
    public void Shared_reports_are_a_sample_of_every_kind()
    {
        var captured = new CapturedReports();
        for (var i = 0; i < 300; i++)
        {
            captured.Add(0x000A, 0, [0x02, (byte)i]);
        }

        captured.Add(0x000A, 0, [0x03, 0x13]);
        var body = SupportRequest.For(Device(), null, false, "0.8.0", "Windows", new SharedReports(19, captured.ToArray())).Body;

        Assert.Equal(8, body.Split(" x 02 ").Length - 1);
        Assert.Contains("1 x 03 13\n", body);
    }

    [Fact]
    public void Confirmed_profile_can_be_offered()
    {
        var request = SupportRequest.ForProfile(
            Device(), "Ajazz AJ199", "{ \"name\": \"a```b\" }", [42, 35], "0.8.0", "Windows");

        Assert.Equal("Profile: Ajazz AJ199 (249A:5C2F)", request.Title);
        Assert.Contains("compared at 42%, 35%\n", request.Body);
        Assert.Equal(3, request.Body.Split("```").Length);
        Assert.NotNull(request.Link);
    }
}
