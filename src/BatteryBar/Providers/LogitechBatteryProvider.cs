using System.Text;
using System.Threading.Channels;
using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Native;

namespace BatteryBar.Providers;

/// <summary>
/// Logitech devices over HID++ 2.0: receivers (Unifying, Lightspeed, Bolt) with up to six paired devices,
/// and devices plugged in directly. Only read requests are sent (feature lookup, name, battery).
/// </summary>
internal sealed class LogitechBatteryProvider(Func<IReadOnlyList<HidCollection>> collections) : IBatteryProvider
{
    private const int LogitechVendor = 0x046D;
    private const int VendorPage = 0xFF00;
    private const int RequestTimeoutMs = 600;
    private const string Source = "Logitech HID++";
    private static readonly TimeSpan RetryAbsentAfter = TimeSpan.FromMinutes(2);

    private readonly Dictionary<string, Slot> _slots = new();
    private readonly Dictionary<string, DateTimeOffset> _absentUntil = new();
    private readonly LastKnownLevels _levels = new();

    private sealed record Slot(string Name, DeviceKind Kind, ushort Feature, byte FeatureIndex);

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken)
    {
        var readings = new List<BatteryReading>();
        var devices = collections()
            .Where(c => c.VendorId == LogitechVendor && c.UsagePage == VendorPage)
            .GroupBy(c => (c.ProductId, Interface: InterfaceKey(c.Path)));

        foreach (var device in devices)
        {
            var longCollection = device.FirstOrDefault(c => c.Usage == 2);
            if (longCollection is null)
            {
                continue;
            }

            await using var channel = HidppChannel.Open(longCollection, device.FirstOrDefault(c => c.Usage == 1));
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
                if (_absentUntil.TryGetValue(key, out var until) && until > DateTimeOffset.Now)
                {
                    continue;
                }

                var reading = await ReadSlotAsync(channel, longCollection, index, key, cancellationToken);
                if (reading is null)
                {
                    _absentUntil[key] = DateTimeOffset.Now + RetryAbsentAfter;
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
                ? _levels.ToReading(id, slot.Name, state, Source, DateTimeOffset.Now, slot.Kind)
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

    // Collections of one USB interface share the instance path up to the "&col" part.
    private static string InterfaceKey(string path)
    {
        var col = path.IndexOf("&col", StringComparison.OrdinalIgnoreCase);
        return col < 0 ? path : path[..col];
    }

    /// <summary>
    /// Writes requests on the long-report collection and listens on both: HID++ 1.0 errors from a receiver
    /// (e.g. "no device at this index") arrive as short reports on the other collection.
    /// </summary>
    private sealed class HidppChannel : IAsyncDisposable
    {
        private readonly FileStream _long;
        private readonly FileStream? _short;
        private readonly Channel<byte[]> _inbox = Channel.CreateUnbounded<byte[]>();
        private readonly CancellationTokenSource _stop = new();
        private readonly Task[] _readers;

        private HidppChannel(FileStream longStream, int longLength, FileStream? shortStream, int shortLength)
        {
            _long = longStream;
            _short = shortStream;
            _readers = shortStream is null
                ? [ReadLoopAsync(longStream, longLength)]
                : [ReadLoopAsync(longStream, longLength), ReadLoopAsync(shortStream, shortLength)];
        }

        public static HidppChannel? Open(HidCollection longCollection, HidCollection? shortCollection)
        {
            var longHandle = HidDevices.OpenForIo(longCollection.Path, overlapped: true);
            if (longHandle.IsInvalid)
            {
                longHandle.Dispose();
                return null;
            }

            FileStream? shortStream = null;
            if (shortCollection is not null)
            {
                var shortHandle = HidDevices.OpenForIo(shortCollection.Path, overlapped: true);
                if (shortHandle.IsInvalid)
                {
                    shortHandle.Dispose();
                }
                else
                {
                    shortStream = new FileStream(shortHandle, FileAccess.ReadWrite, 0, isAsync: true);
                }
            }

            return new HidppChannel(
                new FileStream(longHandle, FileAccess.ReadWrite, 0, isAsync: true), longCollection.InputReportLength,
                shortStream, shortCollection?.InputReportLength ?? 0);
        }

        /// <returns>The reply's parameters, or null on error or timeout.</returns>
        public async Task<byte[]?> RequestAsync(byte device, byte featureIndex, byte function, byte[] parameters, CancellationToken ct)
        {
            while (_inbox.Reader.TryRead(out _))
            {
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(RequestTimeoutMs);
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
            await _long.DisposeAsync();
            if (_short is not null)
            {
                await _short.DisposeAsync();
            }

            await Task.WhenAll(_readers);
            _stop.Dispose();
        }

        private async Task ReadLoopAsync(FileStream stream, int length)
        {
            var buffer = new byte[Math.Max(length, Hidpp.LongReportLength)];
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var read = await stream.ReadAsync(buffer.AsMemory(0, length), _stop.Token);
                    _inbox.Writer.TryWrite(buffer[..read]);
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or ObjectDisposedException)
            {
            }
        }
    }
}
