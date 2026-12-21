using System.Diagnostics;
using System.Reflection;
using BatteryBar.Core.Hid;

namespace BatteryBar.Infrastructure;

/// <summary>Loads built-in profiles (embedded) plus user profiles; user files win so they can override a built-in one.</summary>
internal static class ProfileLoader
{
    public static IReadOnlyList<HidBatteryProfile> Load(string userDirectory)
    {
        var profiles = new List<HidBatteryProfile>();

        if (Directory.Exists(userDirectory))
        {
            foreach (var file in Directory.EnumerateFiles(userDirectory, "*.json").Order())
            {
                profiles.AddRange(TryParse(File.ReadAllText(file), file));
            }
        }

        var assembly = Assembly.GetExecutingAssembly();
        foreach (var resource in assembly.GetManifestResourceNames().Where(n => n.EndsWith(".json", StringComparison.Ordinal)))
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            profiles.AddRange(TryParse(reader.ReadToEnd(), resource));
        }

        return profiles;
    }

    private static IReadOnlyList<HidBatteryProfile> TryParse(string json, string origin)
    {
        try
        {
            return HidBatteryProfile.ParseJson(json);
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or FormatException or InvalidOperationException)
        {
            Debug.WriteLine($"Ignoring invalid profile {origin}: {ex.Message}");
            return [];
        }
    }
}
