using BatteryBar.Core;
using BatteryBar.Core.Hid;

namespace BatteryBar.UI;

/// <summary>What the windows need to add a device: the installed profiles, what is connected and what is being read.</summary>
/// <param name="profilesChanged">Reads the batteries again with the new profiles.</param>
internal sealed class DeviceSupport(
    ProfileCatalog catalog, IHidPort hid, Func<IReadOnlyList<BatteryReading>> readings, Action profilesChanged)
{
    public ProfileCatalog Catalog => catalog;

    public IReadOnlyList<BatteryReading> Readings => readings();

    public Task<IReadOnlyList<HidCollection>> CollectionsAsync() => Task.Run(hid.Enumerate);

    public async Task<IReadOnlyList<ConnectedDevice>> ConnectedAsync() => ConnectedDevice.From(await CollectionsAsync());

    public void ReadAgain() => profilesChanged();

    /// <returns>Null when the profile could not be saved.</returns>
    public InstalledProfile? TryInstall(ProfileInstallation installation)
    {
        try
        {
            var installed = catalog.Install(installation);
            profilesChanged();
            return installed;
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
