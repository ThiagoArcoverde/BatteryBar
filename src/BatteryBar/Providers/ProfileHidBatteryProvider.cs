using System.Collections.Concurrent;
using BatteryBar.Core;
using BatteryBar.Core.Hid;
using BatteryBar.Native;
using static BatteryBar.Native.NativeMethods;

namespace BatteryBar.Providers;

/// <summary>
/// Reads vendor-specific dongles described by a <see cref="HidBatteryProfile"/>: asks and waits for the
/// answer when the profile has a request, or listens continuously when the device pushes its battery.
/// Only devices with a matching profile are ever written to.
/// </summary>
internal sealed class ProfileHidBatteryProvider(
    Func<IReadOnlyList<HidBatteryProfile>> profiles,
    Func<IReadOnlyList<HidCollection>> collections) : IBatteryProvider, IDisposable
{
    private const string Source = "HID profile";

    private readonly CancellationTokenSource _disposed = new();
    private readonly LastKnownLevels _levels = new();
    private readonly ConcurrentDictionary<string, Task> _listeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (BatteryReading Reading, int MaxAgeSeconds)> _pushed = new();

    /// <summary>Raised from a background thread when a pushed report changes a device's level or charging state.</summary>
    public event EventHandler? PushedReadingChanged;

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken)
    {
        var available = profiles();
        if (available.Count == 0)
        {
            return [];
        }

        var readings = new Dictionary<string, BatteryReading>();
        foreach (var collection in collections())
        {
            var id = DeviceIds.Usb(collection.VendorId, collection.ProductId);
            var profile = available.FirstOrDefault(p =>
                p.Matches(collection.VendorId, collection.ProductId, collection.UsagePage, collection.Usage));
            if (profile is null)
            {
                continue;
            }

            var name = profile.Name ?? (collection.Product.Length > 0 ? collection.Product : id);
            if (profile.IsPassive)
            {
                EnsureListener(collection, profile, id, name);
                continue;
            }

            if (readings.ContainsKey(id))
            {
                continue;
            }

            try
            {
                if (await QueryAsync(collection, profile, cancellationToken) is { } state
                    && _levels.ToReading(id, name, state, Source, DateTimeOffset.Now, profile.Kind) is { } reading)
                {
                    readings[id] = reading;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Device asleep, unplugged or busy; try again next poll.
            }
        }

        var now = DateTimeOffset.Now;
        foreach (var (id, (reading, maxAge)) in _pushed)
        {
            if (now - reading.ReadAt <= TimeSpan.FromSeconds(maxAge))
            {
                readings.TryAdd(id, reading);
            }
        }

        return readings.Values.ToArray();
    }

    public void Dispose() => _disposed.Cancel();

    private static async Task<HidBatteryState?> QueryAsync(
        HidCollection collection, HidBatteryProfile profile, CancellationToken cancellationToken)
    {
        var useInput = profile.Response.Type == HidReportKind.Input;
        using var handle = HidDevices.OpenForIo(collection.Path, overlapped: useInput);
        if (handle.IsInvalid)
        {
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(profile.TimeoutMs);

        await using var stream = useInput || profile.Request?.Type == HidReportKind.Output
            ? new FileStream(handle, FileAccess.ReadWrite, 0, isAsync: useInput)
            : null;

        // Start reading before sending so a fast answer is not missed.
        var buffer = new byte[collection.InputReportLength];
        var answer = useInput ? WaitForAnswerAsync(stream!, buffer, profile, timeout.Token) : null;

        var request = profile.Request!;
        var report = profile.BuildRequest(request.Type == HidReportKind.Feature
            ? collection.FeatureReportLength
            : collection.OutputReportLength)!;

        if (request.Type == HidReportKind.Feature)
        {
            if (!HidD_SetFeature(handle, report, report.Length))
            {
                return null;
            }
        }
        else
        {
            await stream!.WriteAsync(report, timeout.Token);
        }

        if (answer is not null)
        {
            return await answer;
        }

        var feature = new byte[collection.FeatureReportLength];
        feature[0] = HexPattern.FirstByteOrZero(profile.Response.Match);
        return HidD_GetFeature(handle, feature, feature.Length) && profile.TryDecode(feature, out var state) ? state : null;
    }

    private static async Task<HidBatteryState?> WaitForAnswerAsync(
        FileStream stream, byte[] buffer, HidBatteryProfile profile, CancellationToken timeout)
    {
        try
        {
            // The collection also carries unrelated reports (acks, other apps' traffic); skip until one matches.
            while (true)
            {
                var read = await stream.ReadAsync(buffer, timeout);
                if (profile.TryDecode(buffer.AsSpan(0, read), out var state))
                {
                    return state;
                }
            }
        }
        catch (OperationCanceledException)
        {
            return null;
        }
    }

    private void EnsureListener(HidCollection collection, HidBatteryProfile profile, string id, string name)
    {
        if (_listeners.TryGetValue(collection.Path, out var running) && !running.IsCompleted)
        {
            return;
        }

        _listeners[collection.Path] = Task.Run(() => ListenAsync(collection, profile, id, name, _disposed.Token));
    }

    private async Task ListenAsync(HidCollection collection, HidBatteryProfile profile, string id, string name, CancellationToken stop)
    {
        try
        {
            // Read-only: pushed-report collections often have no output report and refuse write access.
            using var handle = NativeMethods.CreateFileW(collection.Path, GenericRead, FileShareReadWrite,
                IntPtr.Zero, OpenExisting, FileFlagOverlapped, IntPtr.Zero);
            if (handle.IsInvalid)
            {
                return;
            }

            await using var stream = new FileStream(handle, FileAccess.Read, 0, isAsync: true);
            var buffer = new byte[collection.InputReportLength];
            while (!stop.IsCancellationRequested)
            {
                var read = await stream.ReadAsync(buffer, stop);
                if (profile.TryDecode(buffer.AsSpan(0, read), out var state)
                    && _levels.ToReading(id, name, state, Source, DateTimeOffset.Now, profile.Kind) is { } reading)
                {
                    var changed = !_pushed.TryGetValue(id, out var previous)
                        || previous.Reading.Percent != reading.Percent
                        || previous.Reading.IsCharging != reading.IsCharging;
                    _pushed[id] = (reading, profile.MaxAgeSeconds);
                    if (changed)
                    {
                        PushedReadingChanged?.Invoke(this, EventArgs.Empty);
                    }
                }
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or IOException or UnauthorizedAccessException)
        {
            // Unplugged or shutting down; the next poll starts a new listener if the collection is back.
        }
    }
}
