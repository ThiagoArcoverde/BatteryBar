using System.Reflection;
using BatteryBar.Core.Updates;

namespace BatteryBar.Infrastructure;

internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryBar");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string UpdateStateFile => Path.Combine(DataDirectory, "updates.json");

    public static string ProfilesDirectory => Path.Combine(DataDirectory, "profiles");

    public static string HidReportFile => Path.Combine(DataDirectory, "hid-devices.txt");

    public const string RepositoryUrl = ReleaseFeed.RepositoryUrl;

    /// <summary>Null for a local build that is not a release version.</summary>
    public static ReleaseVersion? Version { get; } = ReleaseVersion.TryParse(
        typeof(AppPaths).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion,
        out var version) ? version : null;
}
