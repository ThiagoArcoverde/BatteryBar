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

    /// <summary>
    /// Passed by the version that installed this one, followed by a token. Part of the update handshake
    /// (docs/updates.md): versions already published use it, so it cannot change.
    /// </summary>
    public const string UpdatedArgument = "--updated";

    public static bool IsBackground(IEnumerable<string> arguments) =>
        arguments.Contains(BackgroundArgument, StringComparer.OrdinalIgnoreCase);

    /// <param name="legacyStartup">
    /// The autostart entry still has no <see cref="BackgroundArgument"/>, so this launch may be Windows signing in:
    /// it stays silent once, until the entry is migrated.
    /// </param>
    /// <param name="updated">Started by an update: only <paramref name="background"/> says whether the window was open.</param>
    public static LaunchView ViewFor(bool background, bool legacyStartup, bool firstRun, bool updated)
    {
        if (background || (legacyStartup && !updated))
        {
            return LaunchView.None;
        }

        return firstRun && !updated ? LaunchView.Welcome : LaunchView.Settings;
    }

    /// <param name="settingsOpen">The settings window was open, so the new version opens it again.</param>
    public static string UpdateArguments(Guid token, bool settingsOpen) =>
        $"{UpdatedArgument} {token:N}{(settingsOpen ? "" : $" {BackgroundArgument}")}";

    /// <summary>The token after <see cref="UpdatedArgument"/>, or null when this launch is not an update.</summary>
    public static Guid? UpdateToken(IReadOnlyList<string> arguments)
    {
        var index = arguments.TakeWhile(a => !a.Equals(UpdatedArgument, StringComparison.OrdinalIgnoreCase)).Count();
        return index + 1 < arguments.Count && Guid.TryParseExact(arguments[index + 1], "N", out var token) ? token : null;
    }

    public static string StartupCommand(string executable) => $"\"{executable}\" {BackgroundArgument}";

    /// <summary>
    /// True for an entry written by 0.3.0 or older for this same executable. An entry for another copy is left alone.
    /// </summary>
    public static bool IsLegacyStartupCommand(string? command, string executable) =>
        command is not null && command.Trim().Trim('"').Equals(executable, StringComparison.OrdinalIgnoreCase);
}
