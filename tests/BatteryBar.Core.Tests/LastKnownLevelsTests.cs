using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

public class LastKnownLevelsTests
{
    [Fact]
    public void Charging_without_level_reuses_last_known_level()
    {
        var levels = new LastKnownLevels();

        levels.ToReading("m", "Mouse", new HidBatteryState(19, false), "t", DateTimeOffset.UnixEpoch);
        var charging = levels.ToReading("m", "Mouse", new HidBatteryState(null, true), "t", DateTimeOffset.UnixEpoch);

        Assert.Equal((19, true), (charging!.Percent, charging.IsCharging));
    }

    [Fact]
    public void Unknown_level_without_history_produces_no_reading()
    {
        Assert.Null(new LastKnownLevels().ToReading("m", "Mouse", new HidBatteryState(null, true), "t", DateTimeOffset.UnixEpoch));
    }
}
