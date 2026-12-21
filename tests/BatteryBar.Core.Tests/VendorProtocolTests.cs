using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests;

public class HidppTests
{
    [Fact]
    public void Builds_long_request_with_software_id()
    {
        var report = Hidpp.GetFeatureIndexRequest(0x01, Hidpp.UnifiedBatteryFeature);

        Assert.Equal(Hidpp.LongReportLength, report.Length);
        Assert.Equal(new byte[] { 0x11, 0x01, 0x00, 0x0A, 0x10, 0x04, 0x00 }, report[..7]);
    }

    [Fact]
    public void Matches_reply_and_skips_other_traffic()
    {
        byte[] reply = [0x11, 0x01, 0x06, 0x1A, 55, 0x08, 0x00, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] notification = [0x11, 0x01, 0x06, 0x00, 55, 0x08, 0x00];
        byte[] otherDevice = [0x11, 0x02, 0x06, 0x1A, 55];

        Assert.Equal(HidppReplyKind.Reply, Hidpp.Match(reply, 0x01, 0x06, 1).Kind);
        Assert.Equal(55, Hidpp.Match(reply, 0x01, 0x06, 1).Parameters[0]);
        Assert.Equal(HidppReplyKind.Unrelated, Hidpp.Match(notification, 0x01, 0x06, 1).Kind);
        Assert.Equal(HidppReplyKind.Unrelated, Hidpp.Match(otherDevice, 0x01, 0x06, 1).Kind);
    }

    [Theory]
    [InlineData(new byte[] { 0x11, 0x03, 0xFF, 0x00, 0x0A, 0x05, 0x00 })] // HID++ 2.0 error
    [InlineData(new byte[] { 0x10, 0x03, 0x8F, 0x00, 0x0A, 0x09, 0x00 })] // HID++ 1.0 error from the receiver
    public void Recognizes_errors(byte[] report)
    {
        Assert.Equal(HidppReplyKind.Error, Hidpp.Match(report, 0x03, 0x00, 0).Kind);
    }

    [Theory]
    [InlineData(new byte[] { 72, 0x04, 0x00 }, 72, false)]
    [InlineData(new byte[] { 40, 0x04, 0x01 }, 40, true)]
    [InlineData(new byte[] { 0, 0x08, 0x00 }, 90, false)] // no percentage: level flags
    [InlineData(new byte[] { 98, 0x08, 0x03 }, 100, true)]
    public void Decodes_unified_battery(byte[] parameters, int percent, bool charging)
    {
        Assert.Equal(new HidBatteryState(percent, charging), Hidpp.DecodeUnified(parameters));
    }

    [Fact]
    public void Battery_errors_give_no_reading()
    {
        Assert.Null(Hidpp.DecodeUnified([50, 0x04, 0x06]));
        Assert.Null(Hidpp.DecodeStatus([50, 0, 0x05]));
    }

    [Fact]
    public void Decodes_battery_status()
    {
        Assert.Equal(new HidBatteryState(30, false), Hidpp.DecodeStatus([30, 20, 0x00]));
        Assert.Equal(new HidBatteryState(null, true), Hidpp.DecodeStatus([0, 0, 0x01]));
    }

    [Theory]
    [InlineData(4200, 100)]
    [InlineData(3811, 50)]
    [InlineData(3835, 55)]
    [InlineData(3400, 0)]
    public void Converts_voltage_with_solaar_curve(int millivolts, int percent)
    {
        Assert.Equal(percent, Hidpp.VoltageToPercent(millivolts));
    }

    [Fact]
    public void Decodes_voltage_report()
    {
        Assert.Equal(new HidBatteryState(50, false), Hidpp.DecodeVoltage([0x0E, 0xE3, 0x00])); // 3811 mV
        Assert.Equal(new HidBatteryState(100, true), Hidpp.DecodeVoltage([0x10, 0x00, 0x81])); // charging, full
    }
}

public class RazerReportTests
{
    [Fact]
    public void Builds_battery_request_with_crc()
    {
        var buffer = RazerReport.Build(0x1F, RazerReport.BatteryClass, RazerReport.BatteryLevelCommand, 0x02);
        var report = buffer.AsSpan(1);

        Assert.Equal(RazerReport.FeatureLength, buffer.Length);
        Assert.Equal(0x00, buffer[0]);
        Assert.Equal(0x1F, report[1]);
        Assert.Equal(new byte[] { 0x02, 0x07, 0x80 }, report[5..8].ToArray());
        // XOR of bytes 2..87: only data size, class and command are non-zero.
        Assert.Equal(0x02 ^ 0x07 ^ 0x80, report[88]);
    }

    [Fact]
    public void Parses_successful_reply()
    {
        var buffer = RazerReport.Build(0x1F, RazerReport.BatteryClass, RazerReport.BatteryLevelCommand, 0x02);
        buffer[1] = (byte)RazerStatus.Successful;
        buffer[1 + 9] = 0x80;

        Assert.True(RazerReport.TryParse(buffer, RazerReport.BatteryClass, RazerReport.BatteryLevelCommand, out var status, out var level));
        Assert.Equal(RazerStatus.Successful, status);
        Assert.Equal(50, RazerReport.LevelToPercent(level));
    }

    [Fact]
    public void Ignores_reply_to_another_command()
    {
        var buffer = RazerReport.Build(0x1F, RazerReport.BatteryClass, RazerReport.ChargingStatusCommand, 0x02);

        Assert.False(RazerReport.TryParse(buffer, RazerReport.BatteryClass, RazerReport.BatteryLevelCommand, out _, out _));
    }

    [Theory]
    [InlineData(255, 100)]
    [InlineData(0, 0)]
    [InlineData(64, 25)]
    public void Scales_level(byte raw, int percent)
    {
        Assert.Equal(percent, RazerReport.LevelToPercent(raw));
    }
}
