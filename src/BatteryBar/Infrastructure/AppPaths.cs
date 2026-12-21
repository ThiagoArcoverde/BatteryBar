namespace BatteryBar.Infrastructure;

internal static class AppPaths
{
    public static string DataDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "BatteryBar");

    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    public static string ProfilesDirectory => Path.Combine(DataDirectory, "profiles");

    public static string HidReportFile => Path.Combine(DataDirectory, "hid-devices.txt");

    public const string RepositoryUrl = "https://github.com/ThiagoArcoverde/BatteryBar";
}
