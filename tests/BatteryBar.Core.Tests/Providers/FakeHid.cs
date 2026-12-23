using System.Threading.Channels;
using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Tests.Providers;

/// <summary>In-memory HID port. Devices answer through callbacks and record everything done to them.</summary>
internal sealed class FakeHid(params FakeHidDevice[] devices) : IHidPort
{
    public List<FakeHidDevice> Devices { get; } = [.. devices];

    public IReadOnlyList<HidCollection> Enumerate() => Devices.Select(d => d.Collection).ToArray();

    public IHidChannel? Open(HidCollection collection, HidAccess access) =>
        Devices.Single(d => d.Collection.Path == collection.Path).Open(access);
}

/// <summary>One collection of a fake device.</summary>
internal sealed class FakeHidDevice(HidCollection collection)
{
    private readonly Lock _lock = new();
    private readonly List<string> _log = [];
    private readonly List<HidAccess> _opened = [];
    private readonly List<byte[]> _written = [];
    private readonly List<byte[]> _featuresSet = [];
    private readonly List<FakeChannel> _open = [];

    public HidCollection Collection { get; } = collection;

    public bool CanOpen { get; set; } = true;

    public Action<byte[]>? OnWrite { get; set; }

    /// <summary>Writes stay pending until cancelled, as when a dongle does not take the report.</summary>
    public bool WritesHang { get; set; }

    public Func<byte[], bool>? OnSetFeature { get; set; }

    public Func<byte[], bool>? OnGetFeature { get; set; }

    /// <summary>Order of the operations: "read", "write", "set-feature", "get-feature".</summary>
    public IReadOnlyList<string> Log => Snapshot(_log);

    public IReadOnlyList<HidAccess> Opened => Snapshot(_opened);

    public IReadOnlyList<byte[]> Written => Snapshot(_written);

    public IReadOnlyList<byte[]> FeaturesSet => Snapshot(_featuresSet);

    public int OpenChannels => Snapshot(_open).Length;

    public static FakeHidDevice Create(
        int vendorId, int productId, int usagePage, int usage = 1, string product = "",
        int input = 0, int output = 0, int feature = 0, string interfaceKey = "if0", string? path = null) =>
        new(new HidCollection(
            path ?? $"{interfaceKey}:{vendorId:x4}:{productId:x4}:{usagePage:x4}:{usage:x4}", interfaceKey,
            vendorId, productId, product, usagePage, usage, input, output, feature));

    public IHidChannel? Open(HidAccess access)
    {
        lock (_lock)
        {
            if (!CanOpen)
            {
                return null;
            }

            var channel = new FakeChannel(this, access);
            _opened.Add(access);
            _open.Add(channel);
            return channel;
        }
    }

    /// <summary>An input report from the device. As with a real one, lost when nobody has the collection open.</summary>
    public void Push(params byte[] report)
    {
        foreach (var channel in Snapshot(_open))
        {
            channel.Inbox.Writer.TryWrite(report);
        }
    }

    /// <summary>Pending and later reads fail, as when the dongle is pulled out.</summary>
    public void Unplug()
    {
        foreach (var channel in Snapshot(_open))
        {
            channel.Inbox.Writer.TryComplete();
        }
    }

    private T[] Snapshot<T>(List<T> list)
    {
        lock (_lock)
        {
            return [.. list];
        }
    }

    private void Record(string operation, List<byte[]>? reports = null, byte[]? report = null)
    {
        lock (_lock)
        {
            _log.Add(operation);
            if (report is not null)
            {
                reports!.Add(report);
            }
        }
    }

    private sealed class FakeChannel(FakeHidDevice device, HidAccess access) : IHidChannel
    {
        public Channel<byte[]> Inbox { get; } = Channel.CreateUnbounded<byte[]>();

        public async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken)
        {
            Require(access != HidAccess.Control);
            device.Record("read");
            try
            {
                var report = await Inbox.Reader.ReadAsync(cancellationToken);
                report.CopyTo(buffer);
                return report.Length;
            }
            catch (ChannelClosedException)
            {
                throw new IOException("Device not connected.");
            }
        }

        public async ValueTask WriteAsync(ReadOnlyMemory<byte> report, CancellationToken cancellationToken)
        {
            Require(access != HidAccess.Listen);
            var copy = report.ToArray();
            device.Record("write", device._written, copy);
            if (device.WritesHang)
            {
                await Task.Delay(Timeout.Infinite, cancellationToken);
            }

            device.OnWrite?.Invoke(copy);
        }

        public bool SetFeature(byte[] report)
        {
            Require(access != HidAccess.Listen);
            var copy = report.ToArray();
            device.Record("set-feature", device._featuresSet, copy);
            return device.OnSetFeature?.Invoke(copy) ?? true;
        }

        public bool GetFeature(byte[] report)
        {
            Require(access != HidAccess.Listen);
            device.Record("get-feature");
            return device.OnGetFeature?.Invoke(report) ?? false;
        }

        public void Dispose()
        {
            lock (device._lock)
            {
                device._open.Remove(this);
            }

            Inbox.Writer.TryComplete();
        }

        private void Require(bool allowed)
        {
            if (!allowed)
            {
                throw new InvalidOperationException($"Not possible on a channel opened for {access}.");
            }
        }
    }
}

/// <summary>Clock that only moves when told to, so timeouts and retries need no waiting.</summary>
internal sealed class ManualTime : TimeProvider
{
    private readonly Lock _lock = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _now;
        }
    }

    public void Advance(TimeSpan by)
    {
        ManualTimer[] due;
        lock (_lock)
        {
            _now += by;
            due = _timers.Where(t => t.Due <= _now).ToArray();
            _timers.RemoveAll(due.Contains);
        }

        foreach (var timer in due)
        {
            timer.Fire();
        }
    }

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, () => callback(state));
        timer.Change(dueTime, period);
        return timer;
    }

    private sealed class ManualTimer(ManualTime time, Action fire) : ITimer
    {
        public DateTimeOffset Due { get; private set; }

        public void Fire() => fire();

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            lock (time._lock)
            {
                time._timers.Remove(this);
                if (dueTime != Timeout.InfiniteTimeSpan)
                {
                    Due = time._now + dueTime;
                    time._timers.Add(this);
                }
            }

            return true;
        }

        public void Dispose()
        {
            lock (time._lock)
            {
                time._timers.Remove(this);
            }
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal static class Eventually
{
    /// <summary>Waits for work on another thread. The limit only matters when the test is going to fail.</summary>
    public static async Task True(Func<bool> condition)
    {
        var limit = Environment.TickCount64 + 30_000;
        while (!condition())
        {
            Assert.True(Environment.TickCount64 < limit, "The condition was not met in time.");
            await Task.Delay(5);
        }
    }
}
