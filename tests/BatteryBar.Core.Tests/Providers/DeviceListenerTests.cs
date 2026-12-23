using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests.Providers;

public class DeviceListenerTests
{
    private const int Vendor = 0x1D57;
    private const int Product = 0xFA65;
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(30);

    private readonly ManualTime _time = new();

    private static FakeHidDevice Collection(int usagePage, int usage, int product = Product, int input = 5, string? path = null) =>
        FakeHidDevice.Create(Vendor, product, usagePage, usage, input: input, output: 64, feature: 64, path: path);

    private Task<IReadOnlyList<CapturedReport>> Listen(FakeHid hid, CancellationToken cancellationToken = default)
    {
        var device = ConnectedDevice.From(hid.Enumerate()).Single(d => d.ProductId == Product);
        return new DeviceListener(hid, _time).ListenAsync(device, Duration, progress: null, cancellationToken);
    }

    private async Task<IReadOnlyList<CapturedReport>> Finish(Task<IReadOnlyList<CapturedReport>> listening)
    {
        await Eventually.True(() =>
        {
            _time.Advance(TimeSpan.FromSeconds(1));
            return listening.IsCompleted;
        });
        return await listening;
    }

    [Fact]
    public async Task Collects_what_the_device_sends_and_never_writes()
    {
        var battery = Collection(0x000A, 0);
        var vendor = Collection(0xFF00, 1);
        var hid = new FakeHid(battery, vendor);
        var listening = Listen(hid);
        await Eventually.True(() => battery.Log.Count == 1 && vendor.Log.Count == 1);

        battery.Push(0x03, 0x30, 0x40, 0x01, 0x13);
        battery.Push(0x03, 0x30, 0x40, 0x01, 0x13);
        await Eventually.True(() => battery.Log.Count == 3);
        var report = Assert.Single(await Finish(listening));

        Assert.Equal((0x000A, 0, 2), (report.UsagePage, report.Usage, report.Times));
        Assert.Equal([0x03, 0x30, 0x40, 0x01, 0x13], report.Data);
        Assert.All(hid.Devices, d =>
        {
            Assert.Equal([HidAccess.Listen], d.Opened);
            Assert.All(d.Log, operation => Assert.Equal("read", operation));
            Assert.Empty(d.Written.Concat(d.FeaturesSet));
            Assert.Equal(0, d.OpenChannels);
        });
    }

    [Fact]
    public async Task Never_opens_mouse_or_keyboard_collections_or_other_devices()
    {
        var allowed = Collection(0x000A, 0);
        FakeHidDevice[] skipped =
        [
            Collection(0x0001, 0x0002), // mouse
            Collection(0x0001, 0x0006), // keyboard
            Collection(0x0001, 0x0001), // pointer
            Collection(0x0001, 0x0007), // keypad
            Collection(0xFF01, 1, input: 0),
            Collection(0x000A, 0, product: 0x0001),
        ];
        var listening = Listen(new FakeHid([allowed, .. skipped]));
        await Eventually.True(() => allowed.Opened.Count == 1);

        await Finish(listening);

        Assert.All(skipped, d => Assert.Empty(d.Opened));
    }

    [Fact]
    public async Task Keeps_listening_when_the_device_comes_back()
    {
        var before = Collection(0x000A, 0, path: "before");
        var hid = new FakeHid(before);
        var listening = Listen(hid);
        await Eventually.True(() => before.Log.Count == 1);
        before.Push(0x03, 0x01);
        await Eventually.True(() => before.Log.Count == 2);

        var after = Collection(0x000A, 0, path: "after");
        hid.Devices[0] = after;
        before.Unplug();
        await Eventually.True(() =>
        {
            if (after.Log.Count == 0)
            {
                _time.Advance(TimeSpan.FromMilliseconds(100));
            }

            return after.Log.Count == 1;
        });
        after.Push(0x03, 0x01);
        await Eventually.True(() => after.Log.Count == 2);

        Assert.Equal(2, Assert.Single(await Finish(listening)).Times);
    }

    [Fact]
    public async Task Cancelling_closes_the_device()
    {
        var device = Collection(0x000A, 0);
        using var cancel = new CancellationTokenSource();
        var listening = Listen(new FakeHid(device), cancel.Token);
        await Eventually.True(() => device.Log.Count == 1);

        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => listening);
        Assert.Equal(0, device.OpenChannels);
    }

    [Fact]
    public async Task Collection_that_cannot_be_opened_is_no_error()
    {
        var device = Collection(0x000A, 0);
        device.CanOpen = false;

        Assert.Empty(await Finish(Listen(new FakeHid(device))));
    }
}
