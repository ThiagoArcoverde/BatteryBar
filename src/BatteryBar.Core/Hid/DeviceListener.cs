namespace BatteryBar.Core.Hid;

/// <param name="Reports">How many reports arrived so far.</param>
public readonly record struct ListenProgress(TimeSpan Elapsed, int Reports);

/// <summary>
/// Collects what a device sends on its own. It only listens: a command that an unknown device does not expect can
/// change its settings or its firmware state.
/// </summary>
public sealed class DeviceListener(IHidPort hid, TimeProvider? time = null)
{
    /// <summary>Long enough for a device that reports once a minute to do it more than once.</summary>
    public static readonly TimeSpan DefaultDuration = TimeSpan.FromMinutes(3);

    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(1);

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    /// <summary>False for collections without input reports and for the ones that carry pointer movement or keystrokes.</summary>
    public static bool CanListenTo(HidCollection collection) =>
        collection.InputReportLength > 0
        // Generic desktop: pointer, mouse, keyboard and keypad.
        && (collection.UsagePage, collection.Usage) is not ((0x0001, 0x0001) or (0x0001, 0x0002) or (0x0001, 0x0006) or (0x0001, 0x0007));

    /// <summary>Listens for the whole <paramref name="duration"/>, also when the device goes away and comes back.</summary>
    /// <exception cref="OperationCanceledException">The user gave up.</exception>
    public async Task<IReadOnlyList<CapturedReport>> ListenAsync(
        ConnectedDevice device, TimeSpan duration, IProgress<ListenProgress>? progress, CancellationToken cancellationToken)
    {
        var captured = new CapturedReports();
        var listeners = new Dictionary<string, Task>(StringComparer.OrdinalIgnoreCase);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var start = _time.GetUtcNow();
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var elapsed = _time.GetUtcNow() - start;
                progress?.Report(new ListenProgress(elapsed, captured.Total));
                if (elapsed >= duration)
                {
                    break;
                }

                // Turning the device off and on may take its collections away and bring them back.
                foreach (var collection in hid.Enumerate().Where(c =>
                             c.VendorId == device.VendorId && c.ProductId == device.ProductId && !c.IsBluetooth && CanListenTo(c)))
                {
                    if (!listeners.TryGetValue(collection.Path, out var running) || running.IsCompleted)
                    {
                        // On its own thread pool item: reads complete right away while a device keeps sending.
                        listeners[collection.Path] = Task.Run(() => CaptureAsync(collection, captured, stop.Token), CancellationToken.None);
                    }
                }

                await Task.Delay(Interval, _time, cancellationToken);
            }
        }
        finally
        {
            await stop.CancelAsync();
            await Task.WhenAll(listeners.Values);
        }

        return captured.ToArray();
    }

    private async Task CaptureAsync(HidCollection collection, CapturedReports captured, CancellationToken stop)
    {
        try
        {
            using var channel = hid.Open(collection, HidAccess.Listen);
            if (channel is null)
            {
                return;
            }

            var buffer = new byte[collection.InputReportLength];
            while (true)
            {
                var read = await channel.ReadAsync(buffer, stop);
                captured.Add(collection.UsagePage, collection.Usage, buffer.AsSpan(0, read));
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            // Unplugged, or the time is up.
        }
    }
}
