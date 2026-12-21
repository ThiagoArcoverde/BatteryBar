namespace BatteryBar.Core.Tests;

public class DeviceKindsTests
{
    [Theory]
    [InlineData("DELUX Mouse", DeviceKind.Mouse)]
    [InlineData("MCHOSE V9 PRO Headset", DeviceKind.Headset)]
    [InlineData("Xbox Wireless Controller", DeviceKind.Controller)]
    [InlineData("Logitech G915 Keyboard", DeviceKind.Keyboard)]
    [InlineData("Galaxy Buds2 Pro", DeviceKind.Headset)]
    [InlineData("JBL Flip 6 speaker", DeviceKind.Speaker)]
    [InlineData("2.4G 8K HS Receiver", DeviceKind.Unknown)]
    [InlineData("Mousepad RGB", DeviceKind.Unknown)]
    [InlineData("", DeviceKind.Unknown)]
    public void Guesses_from_whole_words_in_the_name(string name, DeviceKind expected)
    {
        Assert.Equal(expected, DeviceKinds.FromName(name));
    }

    [Theory]
    [InlineData(0x01, 0x02, DeviceKind.Mouse)]
    [InlineData(0x01, 0x06, DeviceKind.Keyboard)]
    [InlineData(0x01, 0x05, DeviceKind.Controller)]
    [InlineData(0xFF00, 0x01, DeviceKind.Unknown)]
    public void Maps_hid_top_level_usage(int page, int usage, DeviceKind expected)
    {
        Assert.Equal(expected, DeviceKinds.FromHidUsage(page, usage));
    }

    [Theory]
    [InlineData(0x240404u, DeviceKind.Headset)]    // audio/video, wearable headset
    [InlineData(0x240414u, DeviceKind.Speaker)]    // audio/video, loudspeaker
    [InlineData(0x002580u, DeviceKind.Mouse)]      // peripheral, pointing device
    [InlineData(0x002540u, DeviceKind.Keyboard)]   // peripheral, keyboard
    [InlineData(0x002508u, DeviceKind.Controller)] // peripheral, gamepad
    [InlineData(0x5A020Cu, DeviceKind.Phone)]      // phone, smartphone
    public void Maps_bluetooth_class_of_device(uint classOfDevice, DeviceKind expected)
    {
        Assert.Equal(expected, DeviceKinds.FromBluetoothClass(classOfDevice));
    }

    [Fact]
    public void User_choice_overrides_detected_kind()
    {
        var reading = new BatteryReading("usb:1d57:fa65", "Receiver", 50, "t", DateTimeOffset.UnixEpoch, Kind: DeviceKind.Mouse);
        var settings = new AppSettings();

        Assert.Equal(DeviceKind.Mouse, settings.KindFor(reading));
        Assert.Equal(DeviceKind.Keyboard,
            settings.WithDevice(reading.DeviceId, new DeviceSettings { Kind = DeviceKind.Keyboard }).KindFor(reading));
    }

    [Fact]
    public async Task Monitor_fills_unknown_kind_from_name_but_keeps_source_kind()
    {
        var provider = new FakeProvider(
            new BatteryReading("a", "Wireless Headset", 50, "t", DateTimeOffset.UnixEpoch),
            new BatteryReading("b", "Wireless Headset", 50, "t", DateTimeOffset.UnixEpoch, Kind: DeviceKind.Speaker));

        var snapshot = await new BatteryMonitor([provider]).RefreshAsync(new AppSettings(), CancellationToken.None);

        Assert.Equal(DeviceKind.Headset, snapshot.Readings.Single(r => r.DeviceId == "a").Kind);
        Assert.Equal(DeviceKind.Speaker, snapshot.Readings.Single(r => r.DeviceId == "b").Kind);
    }

    private sealed class FakeProvider(params BatteryReading[] readings) : IBatteryProvider
    {
        public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BatteryReading>>(readings);
    }
}
