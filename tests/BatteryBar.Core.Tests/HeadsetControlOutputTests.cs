using BatteryBar.Core.HeadsetControl;

namespace BatteryBar.Core.Tests;

public class HeadsetControlOutputTests
{
    [Fact]
    public void Parses_available_charging_and_skips_unavailable()
    {
        const string json = """
            {
              "name": "HeadsetControl", "device_count": 3,
              "devices": [
                { "status": "success", "device": "Arctis Nova 7", "id_vendor": "0x1038", "id_product": "0x2202",
                  "battery": { "status": "BATTERY_AVAILABLE", "level": 85 } },
                { "status": "success", "device": "Cloud Alpha", "id_vendor": "0x03f0", "id_product": "0x098d",
                  "battery": { "status": "BATTERY_CHARGING", "level": 40 } },
                { "status": "success", "device": "Off Headset", "id_vendor": "0x1", "id_product": "0x2",
                  "battery": { "status": "BATTERY_UNAVAILABLE", "level": -1 } }
              ]
            }
            """;

        var readings = HeadsetControlOutput.Parse(json, DateTimeOffset.UnixEpoch);

        Assert.Equal(2, readings.Count);
        Assert.Equal(("usb:1038:2202", 85, false), (readings[0].DeviceId, readings[0].Percent, readings[0].IsCharging));
        Assert.Equal(("Cloud Alpha", true), (readings[1].Name, readings[1].IsCharging));
    }

    [Fact]
    public void Returns_empty_without_devices()
    {
        Assert.Empty(HeadsetControlOutput.Parse("""{ "device_count": 0 }""", DateTimeOffset.UnixEpoch));
    }
}
