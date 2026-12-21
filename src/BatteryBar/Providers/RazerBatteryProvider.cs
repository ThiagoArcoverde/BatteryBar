using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Native;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Providers;

/// <summary>
/// Razer wireless mice, keyboards and headsets through the 90-byte control report (feature report 0).
/// Only the two battery "get" commands are sent.
/// </summary>
internal sealed class RazerBatteryProvider(Func<IReadOnlyList<HidCollection>> collections) : IBatteryProvider
{
    private const int RazerVendor = 0x1532;
    private const string Source = "Razer";
    private static readonly int[] WaitsMs = [60, 150, 400];
    private static readonly TimeSpan RetryUnsupportedAfter = TimeSpan.FromMinutes(10);

    private readonly Dictionary<string, byte> _transactionIds = new();
    private readonly Dictionary<string, DateTimeOffset> _unsupportedUntil = new();

    public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private IReadOnlyList<BatteryReading> Read(CancellationToken cancellationToken)
    {
        var readings = new List<BatteryReading>();
        foreach (var device in collections().Where(c => c.VendorId == RazerVendor).GroupBy(c => c.ProductId))
        {
            var first = device.First();
            var id = DeviceIds.Usb(first.VendorId, first.ProductId);
            if (_unsupportedUntil.TryGetValue(id, out var until) && until > DateTimeOffset.Now)
            {
                continue;
            }

            var reading = device
                .Where(c => c.FeatureReportLength == RazerReport.FeatureLength)
                .Select(c => TryRead(c, id, cancellationToken))
                .FirstOrDefault(r => r is not null);

            if (reading is null)
            {
                // Wired-only models answer "not supported"; don't ask them every poll.
                _unsupportedUntil[id] = DateTimeOffset.Now + RetryUnsupportedAfter;
                continue;
            }

            var kind = device.Select(c => DeviceKinds.FromHidUsage(c.UsagePage, c.Usage)).FirstOrDefault(k => k != DeviceKind.Unknown);
            readings.Add(reading with { Kind = kind });
        }

        return readings;
    }

    private BatteryReading? TryRead(HidCollection collection, string id, CancellationToken cancellationToken)
    {
        using var handle = HidDevices.OpenForIo(collection.Path, overlapped: false);
        if (handle.IsInvalid)
        {
            return null;
        }

        IEnumerable<byte> candidates = _transactionIds.TryGetValue(id, out var known) ? [known] : RazerReport.TransactionIds;
        foreach (var transactionId in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Query(handle, transactionId, RazerReport.BatteryLevelCommand) is not { } level)
            {
                continue;
            }

            _transactionIds[id] = transactionId;
            var charging = Query(handle, transactionId, RazerReport.ChargingStatusCommand) is { } status ? status != 0 : (bool?)null;
            var name = collection.Product.Length > 0 ? collection.Product : "Razer";
            return new BatteryReading(id, name, RazerReport.LevelToPercent(level), Source, DateTimeOffset.Now, charging);
        }

        return null;
    }

    private static byte? Query(Microsoft.Win32.SafeHandles.SafeFileHandle handle, byte transactionId, byte command)
    {
        var request = RazerReport.Build(transactionId, RazerReport.BatteryClass, command, 0x02);
        if (!HidD_SetFeature(handle, request, request.Length))
        {
            return null;
        }

        // Wireless receivers relay the command to the device; the answer is "busy" until it comes back.
        foreach (var wait in WaitsMs)
        {
            Thread.Sleep(wait);
            var response = new byte[RazerReport.FeatureLength];
            if (!HidD_GetFeature(handle, response, response.Length))
            {
                return null;
            }

            if (!RazerReport.TryParse(response, RazerReport.BatteryClass, command, out var status, out var value))
            {
                // Not our command echoed back yet.
                continue;
            }

            switch (status)
            {
                case RazerStatus.Successful:
                    return value;
                case RazerStatus.Busy:
                case RazerStatus.New:
                    continue;
                default:
                    return null;
            }
        }

        return null;
    }
}
