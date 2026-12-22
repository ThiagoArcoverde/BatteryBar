namespace BatteryBar.Core;

/// <summary>What the first instance shows when it starts.</summary>
public enum LaunchView
{
    /// <summary>Tray icons only.</summary>
    None,
    Settings,
    /// <summary>Settings plus the hint on keeping the icon visible.</summary>
    Welcome,
}

public static class LaunchPolicy
{
    public const string BackgroundArgument = "--background";

    public static bool IsBackground(IEnumerable<string> arguments) =>
        arguments.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase);

    /// <param name="legacyStartup">
    /// The autostart entry still has no <see cref="BackgroundArgument"/>, so this launch may be Windows signing in:
    /// it stays silent once, until the entry is migrated.
    /// </param>
    public static LaunchView ViewFor(bool background, bool legacyStartup, bool firstRun)
    {
        if (background || legacyStartup)
        {
            return LaunchView.None;
        }

        return firstRun ? LaunchView.Welcome : LaunchView.Settings;
    }

    public static string StartupCommand(string executable) => $"\"{executable}\" {BackgroundArgument}";

    /// <summary>
    /// True for an entry written by 0.3.0 or older for this same executable. An entry for another copy is left alone.
    /// </summary>
    public static bool IsLegacyStartupCommand(string? command, string executable) =>
        command is not null && command.Trim().Trim('"').Equals(executable, StringComparison.OrdinalIgnoreCase);
}
