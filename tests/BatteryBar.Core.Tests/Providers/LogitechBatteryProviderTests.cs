using System.Text;
using BatteryBar.Core.Hid;
using BatteryBar.Core.Providers;

namespace BatteryBar.Core.Tests.Providers;

public class LogitechBatteryProviderTests
{
    private const byte NameIndex = 2;
    private const byte BatteryIndex = 6;

    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(600);

    private readonly ManualTime _time = new();
    private readonly FakeHidDevice _long = Collection(usage: 2);
    private readonly FakeHidDevice _short = Collection(usage: 1);
    private readonly Dictionary<byte, Paired> _paired = [];

    private sealed record Paired(string? Name, byte Type, ushort Feature, byte[] Battery);

    public LogitechBatteryProviderTests() => _long.OnWrite = Answer;

    private static FakeHidDevice Collection(int usage, string interfaceKey = "if0") => FakeHidDevice.Create(
        0x046D, 0xC52B, 0xFF00, usage, "USB Receiver",
        input: usage == 2 ? 20 : 7, output: usage == 2 ? 20 : 7, interfaceKey: interfaceKey);

    private LogitechBatteryProvider Provider() => new(new FakeHid(_short, _long), _time);

    // The clock is manual, so a request that wrongly gets no answer would wait forever: fail instead.
    private static Task<IReadOnlyList<BatteryReading>> Read(LogitechBatteryProvider provider) =>
        provider.ReadAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30));

    private void Answer(byte[] request)
    {
        if (!_paired.TryGetValue(request[1], out var device))
        {
            // HID++ 1.0 error of a receiver with nothing at that index: a short report.
            _short.Push(0x10, request[1], 0x8F, request[2], request[3], 0x09, 0x00);
            return;
        }

        _long.Push(Reply(request, device));
    }

    private static byte[] Reply(byte[] request, Paired device)
    {
        var name = Encoding.UTF8.GetBytes(device.Name ?? "");
        byte[] parameters = (request[2], request[3] >> 4) switch
        {
            (0, 0) => (ushort)((request[4] << 8) | request[5]) switch
            {
                Hidpp.DeviceNameFeature => [device.Name is null ? (byte)0 : NameIndex],
                var feature => [feature == device.Feature ? BatteryIndex : (byte)0],
            },
            (NameIndex, 0) => [(byte)name.Length],
            (NameIndex, 1) => name.Skip(request[4]).Take(16).ToArray(),
            (NameIndex, 2) => [device.Type],
            (BatteryIndex, _) => device.Battery,
            _ => throw new InvalidOperationException($"Unexpected request {Convert.ToHexString(request)}"),
        };

        var report = new byte[Hidpp.LongReportLength];
        request.AsSpan(0, 4).CopyTo(report);
        parameters.CopyTo(report, 4);
        return report;
    }

    private static Paired Mouse(byte percent = 72) => new("G Pro Wireless", 3, Hidpp.UnifiedBatteryFeature, [percent, 4, 0]);

    [Fact]
    public async Task Reads_every_device_paired_to_a_receiver()
    {
        _paired[1] = Mouse();
        _paired[3] = new Paired("Logitech MX Keys for Business", 0, Hidpp.BatteryStatusFeature, [40, 30, 1]);

        var readings = await Read(Provider());

        Assert.Equal(
            [
                new BatteryReading("usb:046d:c52b:1", "Logitech G Pro Wireless", 72, "Logitech HID++", _time.GetLocalNow(), false, DeviceKind.Mouse),
                new BatteryReading("usb:046d:c52b:3", "Logitech MX Keys for Business", 40, "Logitech HID++", _time.GetLocalNow(), true, DeviceKind.Keyboard),
            ],
            readings);
        Assert.Equal([HidAccess.Exchange], _long.Opened);
        Assert.Equal([HidAccess.Exchange], _short.Opened);
        Assert.Equal((0, 0), (_long.OpenChannels, _short.OpenChannels));
        // Requests only go out on the long collection.
        Assert.Empty(_short.Written);
    }

    [Fact]
    public async Task Device_plugged_in_directly_has_no_slots()
    {
        _paired[Hidpp.DirectDevice] = Mouse();

        Assert.Equal("usb:046d:c52b", Assert.Single(await Read(Provider())).DeviceId);
        Assert.All(_long.Written, r => Assert.Equal(Hidpp.DirectDevice, r[1]));
    }

    [Theory]
    [InlineData(Hidpp.DirectDevice, "USB Receiver")]
    [InlineData((byte)2, "USB Receiver #2")]
    public async Task Device_without_a_name_uses_the_product_name(byte index, string name)
    {
        _paired[index] = Mouse() with { Name = null };

        Assert.Equal(name, Assert.Single(await Read(Provider())).Name);
    }

    [Fact]
    public async Task Error_reply_ends_the_request_without_waiting()
    {
        Assert.Empty(await Read(Provider()));

        // The clock never moved: every slot was given up because of the error, after one request.
        Assert.Equal(new byte[] { 0xFF, 1, 2, 3, 4, 5, 6 }, _long.Written.Select(r => r[1]));
    }

    [Fact]
    public async Task Silent_slot_is_given_up_after_the_timeout()
    {
        _long.OnWrite = _ => _time.Advance(RequestTimeout);
        var start = _time.GetUtcNow();

        Assert.Empty(await Read(Provider()));
        Assert.Equal(7, _long.Written.Count);
        Assert.Equal(7 * RequestTimeout, _time.GetUtcNow() - start);
    }

    [Fact]
    public async Task Answer_just_before_the_timeout_counts()
    {
        _paired[Hidpp.DirectDevice] = Mouse();
        _long.OnWrite = request =>
        {
            _time.Advance(RequestTimeout - TimeSpan.FromMilliseconds(1));
            Answer(request);
        };

        Assert.Single(await Read(Provider()));
    }

    [Fact]
    public async Task Skips_unrelated_traffic()
    {
        _paired[Hidpp.DirectDevice] = Mouse();
        _long.OnWrite = request =>
        {
            _short.Push(0x10, 0x01, 0x41, 0x04, 0x00, 0x00, 0x00);
            // Same feature and function, asked by other software.
            _long.Push(0x11, request[1], request[2], (byte)((request[3] & 0xF0) | 0x01), 99, 99, 99);
            Answer(request);
        };

        Assert.Equal(72, Assert.Single(await Read(Provider())).Percent);
    }

    [Fact]
    public async Task Absent_slots_are_asked_again_after_two_minutes()
    {
        var provider = Provider();
        await Read(provider);
        _paired[1] = Mouse();

        _time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
        Assert.Empty(await Read(provider));
        Assert.Equal(7, _long.Written.Count);

        _time.Advance(TimeSpan.FromSeconds(1));
        Assert.Single(await Read(provider));
    }

    [Fact]
    public async Task Known_device_is_only_asked_for_its_battery()
    {
        _paired[1] = Mouse(72);
        var provider = Provider();
        await Read(provider);
        var before = _long.Written.Count;
        _paired[1] = Mouse(71);

        Assert.Equal(71, Assert.Single(await Read(provider)).Percent);
        Assert.Equal(Hidpp.Request(1, BatteryIndex, 1), Assert.Single(_long.Written.Skip(before)));
    }

    [Fact]
    public async Task Device_that_stopped_answering_is_discovered_again()
    {
        _paired[1] = Mouse();
        var provider = Provider();
        await Read(provider);

        _paired.Remove(1);
        Assert.Empty(await Read(provider));

        _paired[1] = Mouse() with { Name = "Other mouse" };
        _time.Advance(TimeSpan.FromMinutes(2));
        Assert.Equal("Logitech Other mouse", Assert.Single(await Read(provider)).Name);
    }

    [Fact]
    public async Task Works_without_the_short_collection()
    {
        _short.CanOpen = false;
        _paired[Hidpp.DirectDevice] = Mouse();

        Assert.Single(await Read(Provider()));
    }

    [Fact]
    public async Task Long_collection_that_cannot_be_opened_skips_the_interface()
    {
        _long.CanOpen = false;

        Assert.Empty(await Read(Provider()));
        Assert.Empty(_short.Opened);
    }

    [Fact]
    public async Task Pairs_collections_of_the_same_interface()
    {
        var lonelyShort = Collection(usage: 1, interfaceKey: "if1");

        await Read(new LogitechBatteryProvider(new FakeHid(lonelyShort, _short, _long), _time));

        Assert.Single(_short.Opened);
        Assert.Empty(lonelyShort.Opened);
    }

    [Fact]
    public async Task Receiver_unplugged_while_asking_gives_no_reading()
    {
        _long.OnWrite = _ =>
        {
            _long.Unplug();
            _short.Unplug();
            throw new IOException();
        };

        Assert.Empty(await Read(Provider()));
        Assert.Equal((0, 0), (_long.OpenChannels, _short.OpenChannels));
    }

    [Fact]
    public async Task Receiver_unplugged_while_waiting_times_out()
    {
        _long.OnWrite = _ =>
        {
            _long.Unplug();
            _short.Unplug();
            _time.Advance(RequestTimeout);
        };

        Assert.Empty(await Read(Provider()));
        Assert.Equal((0, 0), (_long.OpenChannels, _short.OpenChannels));
    }

    [Fact]
    public async Task Cancellation_reaches_the_caller_and_closes_the_collections()
    {
        using var cancel = new CancellationTokenSource();
        _long.OnWrite = _ => cancel.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Provider().ReadAsync(cancel.Token).WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal((0, 0), (_long.OpenChannels, _short.OpenChannels));
    }
}
