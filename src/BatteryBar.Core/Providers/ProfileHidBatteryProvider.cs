using System.Collections.Concurrent;
using BatteryBar.Core.Hid;

namespace BatteryBar.Core.Providers;

/// <summary>
/// Reads vendor-specific dongles described by a <see cref="HidBatteryProfile"/>: asks and waits for the
/// answer when the profile has a request, or listens continuously when the device pushes its battery.
/// Only devices with a matching profile are ever written to.
/// </summary>
/// <param name="profiles">
/// The profiles in use, first match wins. It may return other ones later: a device whose profile is not the same
/// instance any more starts over with the new one.
/// </param>
public sealed class ProfileHidBatteryProvider(
    Func<IReadOnlyList<HidBatteryProfile>> profiles,
    IHidPort hid,
    TimeProvider? time = null) : IBatteryProvider, IDisposable
{
    /// <summary>The <see cref="BatteryReading.Source"/> of every reading made with a profile.</summary>
    public const string Source = "HID profile";

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly CancellationTokenSource _disposed = new();
    private readonly LastKnownLevels _levels = new();
    private readonly Dictionary<string, HidBatteryProfile> _selected = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Listener> _listeners = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, (BatteryReading Reading, HidBatteryProfile Profile)> _pushed = new();

    /// <summary>Raised from a background thread when a pushed report changes a device's level or charging state.</summary>
    public event EventHandler? PushedReadingChanged;

    public async Task<IReadOnlyList<BatteryReading>> ReadAsync(CancellationToken cancellationToken)
    {
        var available = profiles();
        var readings = new Dictionary<string, BatteryReading>();
        foreach (var collection in hid.Enumerate())
        {
            var id = DeviceIds.Usb(collection.VendorId, collection.ProductId);
            var profile = available.FirstOrDefault(p =>
                p.Matches(collection.VendorId, collection.ProductId, collection.UsagePage, collection.Usage));
            Select(collection, id, profile);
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
                    && _levels.ToReading(id, name, state, Source, _time.GetLocalNow(), profile.Kind) is { } reading)
                {
                    readings[id] = reading;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Device asleep, unplugged or busy; try again next poll.
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                // The device never accepted the request within the timeout. Only our own timeout ends here: a
                // cancellation that escapes is taken for a shutdown by the callers.
            }
        }

        var now = _time.GetLocalNow();
        foreach (var (id, (reading, profile)) in _pushed)
        {
            // The profile may have been removed while its device was unplugged.
            if (now - reading.ReadAt <= TimeSpan.FromSeconds(profile.MaxAgeSeconds)
                && available.Any(p => ReferenceEquals(p, profile)))
            {
                readings.TryAdd(id, reading);
            }
        }

        return readings.Values.ToArray();
    }

    public void Dispose() => _disposed.Cancel();

    /// <summary>Forgets what another profile knew about the device: it may have used another scale, or been wrong.</summary>
    private void Select(HidCollection collection, string id, HidBatteryProfile? profile)
    {
        if (_selected.TryGetValue(collection.Path, out var previous) && !ReferenceEquals(previous, profile))
        {
            if (_listeners.Remove(collection.Path, out var listener))
            {
                listener.Stop.Cancel();
            }

            _pushed.TryRemove(id, out _);
            _levels.Forget(id);
        }

        if (profile is null)
        {
            _selected.Remove(collection.Path);
        }
        else
        {
            _selected[collection.Path] = profile;
        }
    }

    private async Task<HidBatteryState?> QueryAsync(
        HidCollection collection, HidBatteryProfile profile, CancellationToken cancellationToken)
    {
        var useInput = profile.Response.Type == HidReportKind.Input;
        if ((useInput ? collection.InputReportLength : collection.FeatureReportLength) == 0)
        {
            // The profile expects an answer this collection cannot give, so do not even ask.
            return null;
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        using var channel = hid.Open(collection, useInput ? HidAccess.Exchange : HidAccess.Control);
        if (channel is null)
        {
            return null;
        }

        timeout.CancelAfter(profile.TimeoutMs);

        // Start reading before sending so a fast answer is not missed.
        var buffer = new byte[collection.InputReportLength];
        var answer = useInput ? WaitForAnswerAsync(channel, buffer, profile, timeout.Token) : null;

        var request = profile.Request!;
        var report = profile.BuildRequest(request.Type == HidReportKind.Feature
            ? collection.FeatureReportLength
            : collection.OutputReportLength)!;

        if (request.Type == HidReportKind.Feature)
        {
            if (!channel.SetFeature(report))
            {
                return null;
            }
        }
        else
        {
            await channel.WriteAsync(report, timeout.Token);
        }

        if (answer is not null)
        {
            return await answer;
        }

        var feature = new byte[collection.FeatureReportLength];
        feature[0] = HexPattern.FirstByteOrZero(profile.Response.Match);
        return channel.GetFeature(feature) && profile.TryDecode(feature, out var state) ? state : null;
    }

    private static async Task<HidBatteryState?> WaitForAnswerAsync(
        IHidChannel channel, byte[] buffer, HidBatteryProfile profile, CancellationToken timeout)
    {
        try
        {
            // The collection also carries unrelated reports (acks, other apps' traffic); skip until one matches.
            while (true)
            {
                var read = await channel.ReadAsync(buffer, timeout);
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
        if (collection.InputReportLength == 0
            || (_listeners.TryGetValue(collection.Path, out var running) && !running.Task.IsCompleted))
        {
            return;
        }

        var stop = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token);
        _listeners[collection.Path] = new Listener(
            Task.Run(() => ListenAsync(collection, profile, id, name, stop.Token)), stop);
    }

    private async Task ListenAsync(HidCollection collection, HidBatteryProfile profile, string id, string name, CancellationToken stop)
    {
        try
        {
            // Read-only: pushed-report collections often have no output report and refuse write access.
            using var channel = hid.Open(collection, HidAccess.Listen);
            if (channel is null)
            {
                return;
            }

            var buffer = new byte[collection.InputReportLength];
            while (!stop.IsCancellationRequested)
            {
                var read = await channel.ReadAsync(buffer, stop);
                if (!stop.IsCancellationRequested
                    && profile.TryDecode(buffer.AsSpan(0, read), out var state)
                    && _levels.ToReading(id, name, state, Source, _time.GetLocalNow(), profile.Kind) is { } reading)
                {
                    var changed = !_pushed.TryGetValue(id, out var previous)
                        || previous.Reading.Percent != reading.Percent
                        || previous.Reading.IsCharging != reading.IsCharging;
                    _pushed[id] = (reading, profile);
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

    private sealed record Listener(Task Task, CancellationTokenSource Stop);
}
