using System.Text;
using System.Threading.Channels;
using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Providers;

/// <summary>
/// Logitech devices over HID++ 2.0: receivers (Unifying, Lightspeed, Bolt) with up to six paired devices,
/// and devices plugged in directly. Only read requests are sent (feature lookup, name, battery).
/// </summary>
public sealed class LogitechBatteryProvider(IHidPort hid, TimeProvider? time = null) : IBatteryProvider
{
    private const int LogitechVendor = 0x046D;
    private const int VendorPage = 0xFF00;
    private const string Source = "Logitech HID++";
    private static readonly TimeSpan RequestTimeout = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan RetryAbsentAfter = TimeSpan.FromMinutes(2);

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Dictionary<string, Slot> _slots = new();
    private readonly Dictionary<string, DateTimeOffset> _absentUntil = new();
    private readonly LastKnownLevels _levels = new();

    private sealed record Slot(string Name, DeviceKind Kind, ushort Feature, byte FeatureIndex);

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken)
    {
        var readings = new List<BatteryReading>();
        var devices = hid.Enumerate()
            .Where(c => c.VendorId == LogitechVendor && c.UsagePage == VendorPage)
            .GroupBy(c => (c.ProductId, c.InterfaceKey));

        foreach (var device in devices)
        {
            var longCollection = device.FirstOrDefault(c => c.Usage == 2);
            if (longCollection is null)
            {
                continue;
            }

            await using var channel = HidppChannel.Open(hid, _time, longCollection, device.FirstOrDefault(c => c.Usage == 1));
            if (channel is null)
            {
                continue;
            }

            // Index 0xFF is the device itself when plugged in directly; on a receiver it is the receiver, which
            // has no battery, and the paired devices sit at 1..6.
            foreach (var index in new byte[] { Hidpp.DirectDevice, 1, 2, 3, 4, 5, 6 })
            {
                cancellationToken.ThrowIfCancellationRequested();
                var key = $"{longCollection.Path}|{index}";
                if (_absentUntil.TryGetValue(key, out var until) && until > _time.GetLocalNow())
                {
                    continue;
                }

                var reading = await ReadSlotAsync(channel, longCollection, index, key, cancellationToken);
                if (reading is null)
                {
                    _absentUntil[key] = _time.GetLocalNow() + RetryAbsentAfter;
                    continue;
                }

                readings.Add(reading);
                if (index == Hidpp.DirectDevice)
                {
                    break;
                }
            }
        }

        return readings;
    }

    private async Task<BatteryReading?> ReadSlotAsync(
        HidppChannel channel, HidCollection collection, byte index, string key, CancellationToken cancellationToken)
    {
        try
        {
            if (!_slots.TryGetValue(key, out var slot))
            {
                slot = await DiscoverAsync(channel, collection, index, cancellationToken);
                if (slot is null)
                {
                    return null;
                }

                _slots[key] = slot;
            }

            var reply = await channel.RequestAsync(index, slot.FeatureIndex, Hidpp.BatteryFunction(slot.Feature), [], cancellationToken);
            if (reply is null)
            {
                // Asleep, off or re-paired: rediscover next time, since feature indexes can change.
                _slots.Remove(key);
                return null;
            }

            var id = index == Hidpp.DirectDevice
                ? DeviceIds.Usb(collection.VendorId, collection.ProductId)
                : $"{DeviceIds.Usb(collection.VendorId, collection.ProductId)}:{index}";
            return Hidpp.DecodeBattery(slot.Feature, reply) is { } state
                ? _levels.ToReading(id, slot.Name, state, Source, _time.GetLocalNow(), slot.Kind)
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static async Task<Slot?> DiscoverAsync(HidppChannel channel, HidCollection collection, byte index, CancellationToken ct)
    {
        foreach (var feature in Hidpp.BatteryFeatures)
        {
            var featureIndex = await GetFeatureIndexAsync(channel, index, feature, ct);
            if (featureIndex is null)
            {
                // No answer at all: nothing at this index (or the receiver itself), stop asking.
                return null;
            }

            if (featureIndex == 0)
            {
                continue;
            }

            var (name, kind) = await ReadNameAsync(channel, index, ct);
            var fallback = collection.Product.Length > 0 ? collection.Product : "Logitech";
            return new Slot(name ?? (index == Hidpp.DirectDevice ? fallback : $"{fallback} #{index}"), kind, feature, featureIndex.Value);
        }

        return null;
    }

    /// <returns>The feature index, 0 when unsupported, null when nothing answered.</returns>
    private static async Task<byte?> GetFeatureIndexAsync(HidppChannel channel, byte index, ushort feature, CancellationToken ct)
    {
        var reply = await channel.RequestAsync(index, 0, 0, [(byte)(feature >> 8), (byte)feature], ct);
        return reply is { Length: > 0 } ? reply[0] : null;
    }

    private static async Task<(string? Name, DeviceKind Kind)> ReadNameAsync(HidppChannel channel, byte index, CancellationToken ct)
    {
        var nameIndex = await GetFeatureIndexAsync(channel, index, Hidpp.DeviceNameFeature, ct);
        if (nameIndex is not { } feature || feature == 0)
        {
            return (null, DeviceKind.Unknown);
        }

        var length = await channel.RequestAsync(index, feature, 0, [], ct) is [var count, ..] ? count : 0;
        var name = new StringBuilder();
        while (name.Length < length && await channel.RequestAsync(index, feature, 1, [(byte)name.Length], ct) is { } chunk)
        {
            var text = Encoding.UTF8.GetString(chunk).TrimEnd('\0');
            if (text.Length == 0)
            {
                break;
            }

            name.Append(text[..Math.Min(text.Length, length - name.Length)]);
        }

        var kind = await channel.RequestAsync(index, feature, 2, [], ct) is [var type, ..]
            ? Hidpp.KindFromDeviceType(type)
            : DeviceKind.Unknown;
        var trimmed = name.ToString().Trim();
        return (trimmed.Length > 0 ? $"Logitech {trimmed}".Replace("Logitech Logitech", "Logitech") : null, kind);
    }

    /// <summary>
    /// Writes requests on the long-report collection and listens on both: HID++ 1.0 errors from a receiver
    /// (e.g. "no device at this index") arrive as short reports on the other collection.
    /// </summary>
    private sealed class HidppChannel : IAsyncDisposable
    {
        private readonly TimeProvider _time;
        private readonly IHidChannel _long;
        private readonly IHidChannel? _short;
        private readonly Channel<byte[]> _inbox = Channel.CreateUnbounded<byte[]>();
        private readonly CancellationTokenSource _stop = new();
        private readonly Task[] _readers;

        private HidppChannel(TimeProvider time, IHidChannel longChannel, int longLength, IHidChannel? shortChannel, int shortLength)
        {
            _time = time;
            _long = longChannel;
            _short = shortChannel;
            _readers = shortChannel is null
                ? [ReadLoopAsync(longChannel, longLength)]
                : [ReadLoopAsync(longChannel, longLength), ReadLoopAsync(shortChannel, shortLength)];
        }

        public static HidppChannel? Open(IHidPort hid, TimeProvider time, HidCollection longCollection, HidCollection? shortCollection)
        {
            var longChannel = hid.Open(longCollection, HidAccess.Exchange);
            if (longChannel is null)
            {
                return null;
            }

            var shortChannel = shortCollection is null ? null : hid.Open(shortCollection, HidAccess.Exchange);
            return new HidppChannel(
                time, longChannel, longCollection.InputReportLength, shortChannel, shortCollection?.InputReportLength ?? 0);
        }

        /// <returns>The reply's parameters, or null on error or timeout.</returns>
        public async Task<byte[]?> RequestAsync(byte device, byte featureIndex, byte function, byte[] parameters, CancellationToken ct)
        {
            while (_inbox.Reader.TryRead(out _))
            {
            }

            using var timer = new CancellationTokenSource(RequestTimeout, _time);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct, timer.Token);
            try
            {
                await _long.WriteAsync(Hidpp.Request(device, featureIndex, function, parameters), timeout.Token);
                while (true)
                {
                    var report = await _inbox.Reader.ReadAsync(timeout.Token);
                    var reply = Hidpp.Match(report, device, featureIndex, function);
                    switch (reply.Kind)
                    {
                        case HidppReplyKind.Reply:
                            return reply.Parameters;
                        case HidppReplyKind.Error:
                            return null;
                    }
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return null;
            }
        }

        public async ValueTask DisposeAsync()
        {
            _stop.Cancel();
            _long.Dispose();
            _short?.Dispose();
            await Task.WhenAll(_readers);
            _stop.Dispose();
        }

        private async Task ReadLoopAsync(IHidChannel channel, int length)
        {
            var buffer = new byte[Math.Max(length, Hidpp.LongReportLength)];
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var read = await channel.ReadAsync(buffer.AsMemory(0, length), _stop.Token);
                    _inbox.Writer.TryWrite(buffer[..read]);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
            {
            }
        }
    }
}
