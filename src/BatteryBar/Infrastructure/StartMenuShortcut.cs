using BatteryBar.Native;

namespace BatteryBar.Infrastructure;

/// <summary>Per-user Start menu entry. The file itself is the state, so deleting it by hand also turns the option off.</summary>
internal static class StartMenuShortcut
{
    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Programs), "BatteryBar.lnk");

    public static bool Exists => File.Exists(FilePath);

    public static void Apply(bool enabled)
    {
        if (!enabled)
        {
            File.Delete(FilePath);
        }
        else if (Environment.ProcessPath is { } executable)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            ShellLink.Create(FilePath, executable, "BatteryBar");
        }
    }
}
