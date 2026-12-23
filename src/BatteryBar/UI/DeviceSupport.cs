using BatteryBar.Core;
using BatteryBar.Core.Hid;

namespace BatteryBar.UI;

/// <summary>What the windows need to add a device: the installed profiles, what is connected and what is being read.</summary>
/// <param name="profilesChanged">Reads the batteries again with the new profiles.</param>
internal sealed class DeviceSupport(
    ProfileCatalog catalog, IHidPort hid, Func<IReadOnlyList<BatteryReading>> readings, Action profilesChanged)
{
    // In memory only, and for as long as the app runs: the second level may come hours after the first.
    private readonly Dictionary<string, BatteryDetection> _detections = [];

    public ProfileCatalog Catalog => catalog;

    public IReadOnlyList<BatteryReading> Readings => readings();

    public Task<IReadOnlyList<HidCollection>> CollectionsAsync() => Task.Run(hid.Enumerate);

    public async Task<IReadOnlyList<ConnectedDevice>> ConnectedAsync() => ConnectedDevice.From(await CollectionsAsync());

    public BatteryDetection DetectionFor(ConnectedDevice device)
    {
        if (!_detections.TryGetValue(device.Id, out var detection))
        {
            _detections[device.Id] = detection = new BatteryDetection();
        }

        return detection;
    }

    /// <summary>Never writes to the device. See <see cref="DeviceListener"/>.</summary>
    public Task<IReadOnlyList<CapturedReport>> ListenAsync(
        ConnectedDevice device, IProgress<ListenProgress> progress, CancellationToken cancellationToken) =>
        Task.Run(() => new DeviceListener(hid).ListenAsync(device, DeviceListener.DefaultDuration, progress, cancellationToken), cancellationToken);

    public void ReadAgain() => profilesChanged();

    /// <returns>Null when the profile could not be saved.</returns>
    /// <param name="testLevel">The level at which the profile was detected, or null for one that somebody made.</param>
    public InstalledProfile? TryInstall(ProfileInstallation installation, int? testLevel)
    {
        try
        {
            var installed = catalog.Install(installation, testLevel);
            profilesChanged();
            return installed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <returns>Null when the file could not be renamed.</returns>
    public InstalledProfile? TryConfirm(InstalledProfile file, BatteryReading reading)
    {
        try
        {
            var confirmed = catalog.Confirm(file, reading);
            profilesChanged();
            return confirmed;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <returns>False when the file could not be deleted.</returns>
    public bool TryRemove(InstalledProfile file)
    {
        try
        {
            catalog.Remove(file);
            profilesChanged();
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
