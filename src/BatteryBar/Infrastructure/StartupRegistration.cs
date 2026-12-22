using BatteryBar.Core;
using Microsoft.Win32;

namespace BatteryBar.Infrastructure;

/// <summary>Per-user autostart through the HKCU Run key: no admin rights or installer needed.</summary>
internal static class StartupRegistration
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "BatteryBar";

    public static void Apply(bool enabled)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
        if (enabled && Environment.ProcessPath is { } exe)
        {
            key.SetValue(ValueName, LaunchPolicy.StartupCommand(exe));
        }
        else
        {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
        }
    }

    /// <summary>Adds the background argument to an entry written by an older version; true when there was one.</summary>
    public static bool MigrateLegacyEntry()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (Environment.ProcessPath is not { } exe ||
            !LaunchPolicy.IsLegacyStartupCommand(key?.GetValue(ValueName) as string, exe))
        {
            return false;
        }

        Apply(enabled: true);
        return true;
    }
}
