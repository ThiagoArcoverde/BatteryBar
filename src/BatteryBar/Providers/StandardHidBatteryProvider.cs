using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Native;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Providers;

/// <summary>
/// Reads devices that report the HID standard "Battery Strength" usage (Generic Device Controls page),
/// used by some wireless keyboards, mice, styluses and controllers.
/// </summary>
internal sealed class StandardHidBatteryProvider(Func<IReadOnlyList<HidCollection>> collections) : IBatteryProvider
{
    private const ushort GenericDeviceControlsPage = 0x06;
    private const ushort BatteryStrengthUsage = 0x20;
    private const int HidpInput = 0;
    private const int HidpFeature = 2;
    private const int ValueCapsSize = 72;

    public Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken) =>
        Task.Run(() => Read(cancellationToken), cancellationToken);

    private IReadOnlyList<BatteryReading> Read(CancellationToken cancellationToken)
    {
        var readings = new List<BatteryReading>();
        foreach (var collection in collections())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (TryRead(collection) is { } percent)
            {
                var name = collection.Product.Length > 0 ? collection.Product : $"HID {collection.VendorId:X4}:{collection.ProductId:X4}";
                readings.Add(new BatteryReading(
                    DeviceIds.Usb(collection.VendorId, collection.ProductId), name, percent, "HID", DateTimeOffset.Now,
                    Kind: DeviceKinds.FromHidUsage(collection.UsagePage, collection.Usage)));
            }
        }

        return readings;
    }

    private static int? TryRead(HidCollection collection)
    {
        using var handle = HidDevices.OpenForQuery(collection.Path);
        if (handle.IsInvalid || !HidD_GetPreparsedData(handle, out var preparsed))
        {
            return null;
        }

        try
        {
            HidP_GetCaps(preparsed, out var caps);
            foreach (var (reportType, count, length) in new[]
                     {
                         (HidpFeature, caps.NumberFeatureValueCaps, collection.FeatureReportLength),
                         (HidpInput, caps.NumberInputValueCaps, collection.InputReportLength),
                     })
            {
                if (count == 0 || length == 0 || FindBatteryCap(reportType, count, preparsed) is not { } cap)
                {
                    continue;
                }

                var report = new byte[length];
                report[0] = cap.ReportId;
                var ok = reportType == HidpFeature
                    ? HidD_GetFeature(handle, report, report.Length)
                    : HidD_GetInputReport(handle, report, report.Length);

                if (ok && HidP_GetUsageValue(reportType, GenericDeviceControlsPage, 0, BatteryStrengthUsage,
                        out var value, preparsed, report, report.Length) == HidpStatusSuccess)
                {
                    var range = Math.Max(cap.LogicalMax - cap.LogicalMin, 1);
                    return (int)Math.Round(((int)value - cap.LogicalMin) * 100.0 / range);
                }
            }

            return null;
        }
        finally
        {
            HidD_FreePreparsedData(preparsed);
        }
    }

    private static (byte ReportId, int LogicalMin, int LogicalMax)? FindBatteryCap(int reportType, ushort count, IntPtr preparsed)
    {
        var raw = new byte[ValueCapsSize * count];
        var length = count;
        if (HidP_GetValueCaps(reportType, raw, ref length, preparsed) != HidpStatusSuccess)
        {
            return null;
        }

        // HIDP_VALUE_CAPS: UsagePage@0, ReportID@2, IsRange@12, LogicalMin@40, LogicalMax@44, Usage/UsageMin@56, UsageMax@58.
        for (var i = 0; i < length; i++)
        {
            var o = i * ValueCapsSize;
            var page = BitConverter.ToUInt16(raw, o);
            var isRange = raw[o + 12] != 0;
            var usageMin = BitConverter.ToUInt16(raw, o + 56);
            var usageMax = isRange ? BitConverter.ToUInt16(raw, o + 58) : usageMin;

            if (page == GenericDeviceControlsPage && usageMin <= BatteryStrengthUsage && BatteryStrengthUsage <= usageMax)
            {
                return (raw[o + 2], BitConverter.ToInt32(raw, o + 40), BitConverter.ToInt32(raw, o + 44));
            }
        }

        return null;
    }
}
