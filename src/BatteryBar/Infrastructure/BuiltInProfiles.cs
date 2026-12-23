using System.Reflection;
using BatteryBar.Core.Hid;

namespace BatteryBar.Infrastructure;

/// <summary>The profiles embedded in the executable. A test checks all of them.</summary>
internal static class BuiltInProfiles
{
    public static IReadOnlyList<HidBatteryProfile> Load()
    {
        var assembly = Assembly.GetExecutingAssembly();
        return assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("profiles.", StringComparison.Ordinal) && n.EndsWith(".json", StringComparison.Ordinal))
            .SelectMany(n =>
            {
                using var reader = new StreamReader(assembly.GetManifestResourceStream(n)!);
                return HidProfileFile.Parse(reader.ReadToEnd()).Profiles;
            })
            .ToArray();
    }
}
