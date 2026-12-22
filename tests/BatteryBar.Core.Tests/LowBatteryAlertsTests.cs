namespace BatteryBar.Core.Tests;

public class LowBatteryAlertsTests
{
    private static readonly AppSettings Settings = new() { DefaultThreshold = 20 };

    private static BatteryReading Reading(int percent, string id = "mouse") =>
        new(id, id, percent, "test", DateTimeOffset.UnixEpoch);

    [Fact]
    public void Alerts_once_when_reaching_threshold()
    {
        var alerts = new LowBatteryAlerts();

        Assert.Empty(alerts.Evaluate([Reading(21)], Settings));
        var first = alerts.Evaluate([Reading(20)], Settings);
        var second = alerts.Evaluate([Reading(15)], Settings);

        var alert = Assert.Single(first);
        Assert.Equal(20, alert.Threshold);
        Assert.Empty(second);
    }

    [Fact]
    public void Does_not_rearm_while_oscillating_inside_margin()
    {
        var alerts = new LowBatteryAlerts();
        alerts.Evaluate([Reading(19)], Settings);

        Assert.Empty(alerts.Evaluate([Reading(24)], Settings));
        Assert.Empty(alerts.Evaluate([Reading(19)], Settings));
    }

    [Fact]
    public void Rearms_after_recharging_above_margin()
    {
        var alerts = new LowBatteryAlerts();
        alerts.Evaluate([Reading(19)], Settings);

        alerts.Evaluate([Reading(20 + LowBatteryAlerts.RearmMargin)], Settings);

        Assert.Single(alerts.Evaluate([Reading(18)], Settings));
    }

    [Fact]
    public void Device_that_disappears_and_returns_still_low_does_not_alert_again()
    {
        var alerts = new LowBatteryAlerts();
        alerts.Evaluate([Reading(15)], Settings);

        Assert.Empty(alerts.Evaluate([], Settings));
        Assert.Empty(alerts.Evaluate([Reading(15)], Settings));
    }

    [Fact]
    public void Device_recharged_while_away_alerts_on_the_next_discharge()
    {
        var alerts = new LowBatteryAlerts();
        alerts.Evaluate([Reading(15)], Settings);
        alerts.Evaluate([], Settings);

        Assert.Empty(alerts.Evaluate([Reading(90)], Settings));
        Assert.Single(alerts.Evaluate([Reading(20)], Settings));
    }

    [Fact]
    public void Uses_per_device_threshold_and_respects_disabled_alerts()
    {
        var settings = Settings
            .WithDevice("headset", new DeviceSettings { Threshold = 40 })
            .WithDevice("keyboard", new DeviceSettings { AlertsEnabled = false });
        var alerts = new LowBatteryAlerts();

        var result = alerts.Evaluate([Reading(35, "headset"), Reading(5, "keyboard"), Reading(35, "mouse")], settings);

        var alert = Assert.Single(result);
        Assert.Equal("headset", alert.Reading.DeviceId);
        Assert.Equal(40, alert.Threshold);
    }

    [Fact]
    public void Master_switch_off_silences_every_device()
    {
        var alerts = new LowBatteryAlerts();

        Assert.Empty(alerts.Evaluate([Reading(5), Reading(5, "headset")], Settings with { AlertsEnabled = false }));
    }

    [Fact]
    public void Turning_master_switch_back_on_alerts_devices_already_low()
    {
        var alerts = new LowBatteryAlerts();
        alerts.Evaluate([Reading(10)], Settings with { AlertsEnabled = false });

        Assert.Single(alerts.Evaluate([Reading(10)], Settings));
    }

    [Fact]
    public void Old_settings_files_keep_alerts_on()
    {
        var settings = System.Text.Json.JsonSerializer.Deserialize<AppSettings>("""{ "DefaultThreshold": 30 }""")!;

        Assert.True(settings.AlertsEnabled);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(150, 99)]
    public void Threshold_is_clamped(int configured, int expected)
    {
        var settings = new AppSettings { DefaultThreshold = configured };

        Assert.Equal(expected, settings.ThresholdFor("any"));
    }
}
