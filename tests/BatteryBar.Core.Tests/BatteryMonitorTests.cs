namespace BatteryBar.Core.Tests;

public class BatteryMonitorTests
{
    private sealed class FakeProvider(params BatteryReading[] readings) : IBatteryProvider
    {
        public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<BatteryReading>>(readings);
    }

    private sealed class FailingProvider : IBatteryProvider
    {
        public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken) =>
            throw new IOException("device unplugged");
    }

    private static BatteryReading Reading(string id, string name, int percent, string source = "a") =>
        new(id, name, percent, source, DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task Earlier_provider_wins_when_two_report_the_same_device()
    {
        var monitor = new BatteryMonitor([
            new FakeProvider(Reading("usb:1", "Headset", 80, "profile")),
            new FakeProvider(Reading("usb:1", "Headset", 70, "headsetcontrol"), Reading("bt:2", "Mouse", 50)),
        ]);

        var snapshot = await monitor.RefreshAsync(new AppSettings(), CancellationToken.None);

        Assert.Equal(["Headset", "Mouse"], snapshot.Readings.Select(r => r.Name));
        Assert.Equal("profile", snapshot.Readings[0].Source);
    }

    [Fact]
    public async Task Failing_provider_does_not_hide_others()
    {
        var monitor = new BatteryMonitor([new FailingProvider(), new FakeProvider(Reading("bt:2", "Mouse", 10))]);

        var snapshot = await monitor.RefreshAsync(new AppSettings(), CancellationToken.None);

        Assert.Single(snapshot.Readings);
        Assert.Single(snapshot.Alerts);
    }

    [Fact]
    public async Task Cancellation_propagates()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        var monitor = new BatteryMonitor([new CancellingProvider()]);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => monitor.RefreshAsync(new AppSettings(), cts.Token));
    }

    private sealed class CancellingProvider : IBatteryProvider
    {
        public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<BatteryReading>>([]);
        }
    }
}
