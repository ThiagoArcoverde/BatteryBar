using System.Text;
using BatteryBar.Core.Providers;

namespace BatteryBar.Core.Hid;

/// <summary>A file in the user's profiles folder, usable or not.</summary>
public sealed record InstalledProfile(string FileName, ProfileFileContent Content)
{
    public string Name => ProfileCatalog.NameOf(Content.Profiles) ?? FileName;

    public DeviceKind Kind => Content.Profiles is [var first, ..] ? first.Kind : DeviceKind.Unknown;
}

/// <summary>A profile that was checked and can be installed.</summary>
/// <param name="Replaces">Installed files for the same device, which would be deleted.</param>
/// <param name="OverridesBuiltIn">BatteryBar already knows the device; the new profile is used instead.</param>
public sealed record ProfileInstallation(
    string Text, ProfileFileContent Content, IReadOnlyList<InstalledProfile> Replaces, bool OverridesBuiltIn)
{
    public string Name => ProfileCatalog.NameOf(Content.Profiles) ?? Devices[0];

    /// <summary>USB ids of the devices it is for.</summary>
    public IReadOnlyList<string> Devices { get; } = Content.Profiles
        .SelectMany(p => p.ProductIds, (p, product) => $"{p.VendorIdValue:X4}:{HexBytes.ParseNumber(product):X4}")
        .Distinct().ToArray();

    /// <summary>What it sends to the device, in hex. Empty for profiles that only listen.</summary>
    public IReadOnlyList<string> Commands { get; } = Content.Profiles
        .Where(p => p.Request is not null)
        .Select(p => string.Join(' ', HexBytes.Parse(p.Request!.Data).Select(b => b.ToString("X2"))))
        .Distinct().ToArray();

    public bool NeedsConfirmation => Commands.Count > 0 || Replaces.Count > 0 || OverridesBuiltIn;
}

public enum ProfileStatus
{
    /// <summary>The device gives its level.</summary>
    Working,

    /// <summary>The device is connected but gave no level, or none yet.</summary>
    NoAnswer,

    NotConnected,

    /// <summary>The file has a problem and is not used.</summary>
    Unusable,
}

/// <summary>
/// The profiles in use: the user's files first, so they win over the built-in ones for the same device.
/// A file that did not change keeps its <see cref="HidBatteryProfile"/> instances across reloads, which is how
/// the provider knows what to leave running.
/// </summary>
/// <param name="delete">Takes the full path. The app sends files to the recycle bin instead of deleting them.</param>
public sealed class ProfileCatalog(string directory, IReadOnlyList<HidBatteryProfile> builtIn, Action<string>? delete = null)
{
    private readonly Action<string> _delete = delete ?? File.Delete;
    private Dictionary<string, (string Text, InstalledProfile File)> _files = new(StringComparer.OrdinalIgnoreCase);

    public IReadOnlyList<InstalledProfile> Installed { get; private set; } = [];

    public IReadOnlyList<HidBatteryProfile> Profiles { get; private set; } = [.. builtIn];

    /// <summary>Reads the folder again. Never throws: a file that cannot be read is listed with its problem.</summary>
    public void Reload()
    {
        var files = new Dictionary<string, (string Text, InstalledProfile File)>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in Paths())
        {
            var name = Path.GetFileName(path);
            if (ReadText(path) is not { } text)
            {
                files[name] = ("", new InstalledProfile(name, new([], new ProfileProblem(ProfileProblemKind.Unreadable))));
            }
            else if (_files.TryGetValue(name, out var known) && known.Text == text && known.File.Content.Problem?.Kind != ProfileProblemKind.Unreadable)
            {
                files[name] = known;
            }
            else
            {
                files[name] = (text, new InstalledProfile(name, HidProfileFile.Parse(text)));
            }
        }

        _files = files;
        Installed = files.Values.Select(f => f.File).ToArray();
        Profiles = [.. Installed.SelectMany(f => f.Content.Profiles), .. builtIn];
    }

    /// <returns>Null when the file cannot be read or is far too large.</returns>
    public static string? ReadText(string path)
    {
        try
        {
            return new FileInfo(path).Length <= HidProfileFile.MaxLength ? File.ReadAllText(path) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Checks a profile without changing anything.</summary>
    /// <returns>Either what installing it would do, or what is wrong with it.</returns>
    public (ProfileInstallation? Installation, ProfileProblem? Problem) Check(string text)
    {
        text = WithoutCodeFence(text);
        var content = HidProfileFile.Parse(text);
        if (content.Problem is not null)
        {
            return (null, content.Problem);
        }

        return (new ProfileInstallation(
            text, content,
            Installed.Where(f => Overlap(f.Content.Profiles, content.Profiles)).ToArray(),
            Overlap(builtIn, content.Profiles)), null);
    }

    /// <exception cref="IOException">The folder cannot be written to.</exception>
    /// <exception cref="UnauthorizedAccessException">The folder cannot be written to.</exception>
    public InstalledProfile Install(ProfileInstallation installation)
    {
        Directory.CreateDirectory(directory);
        var temporary = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temporary, installation.Text);
            foreach (var replaced in installation.Replaces.Select(f => Path.Combine(directory, f.FileName)).Where(File.Exists))
            {
                _delete(replaced);
            }

            var target = FreePath(FileNameFor(installation));
            File.Move(temporary, target);
            Reload();
            return _files[Path.GetFileName(target)].File;
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <exception cref="IOException">The file cannot be deleted.</exception>
    /// <exception cref="UnauthorizedAccessException">The file cannot be deleted.</exception>
    public void Remove(InstalledProfile file)
    {
        var path = Path.Combine(directory, file.FileName);
        if (File.Exists(path))
        {
            _delete(path);
        }

        Reload();
    }

    /// <param name="since">Ignores older readings, which another profile may have made.</param>
    public static ProfileStatus StatusOf(
        InstalledProfile file, IReadOnlyList<ConnectedDevice> connected, IReadOnlyList<BatteryReading> readings,
        DateTimeOffset since = default) =>
        StatusOf(file, connected, readings, since, out _);

    /// <param name="reading">The one that shows that the profile works.</param>
    public static ProfileStatus StatusOf(
        InstalledProfile file, IReadOnlyList<ConnectedDevice> connected, IReadOnlyList<BatteryReading> readings,
        DateTimeOffset since, out BatteryReading? reading)
    {
        reading = null;
        if (file.Content.Problem is not null)
        {
            return ProfileStatus.Unusable;
        }

        // By USB id only: a profile that names the wrong interface has its device connected, but no answer.
        var devices = connected.Where(d => file.Content.Profiles.Any(p => IsFor(p, d.VendorId, d.ProductId))).ToArray();
        if (devices.Length == 0)
        {
            return ProfileStatus.NotConnected;
        }

        // Other sources may read the same device, which says nothing about the profile.
        reading = readings.FirstOrDefault(r =>
            r.Source == ProfileHidBatteryProvider.Source && r.ReadAt >= since && devices.Any(d => d.HasReading([r])));
        return reading is null ? ProfileStatus.NoAnswer : ProfileStatus.Working;
    }

    internal static string? NameOf(IReadOnlyList<HidBatteryProfile> profiles)
    {
        var names = profiles.Select(p => PlainText.OneLine(p.Name)).Where(n => n.Length > 0).Distinct().ToArray();
        return names.Length == 0 ? null : PlainText.OneLine(string.Join(", ", names));
    }

    private static bool IsFor(HidBatteryProfile profile, int vendorId, int productId) =>
        profile.VendorIdValue == vendorId && profile.ProductIds.Any(p => HexBytes.ParseNumber(p) == productId);

    private static bool Overlap(IReadOnlyList<HidBatteryProfile> some, IReadOnlyList<HidBatteryProfile> others) =>
        some.Any(a => others.Any(b =>
            b.ProductIds.Any(p => IsFor(a, b.VendorIdValue, HexBytes.ParseNumber(p)))
            && CanBeEqual(a.UsagePage, b.UsagePage)
            && CanBeEqual(a.Usage, b.Usage)));

    private static bool CanBeEqual(string? a, string? b) =>
        a is null || b is null || HexBytes.ParseNumber(a) == HexBytes.ParseNumber(b);

    /// <summary>People get profiles as a code block in a comment, and may copy the fence with it.</summary>
    private static string WithoutCodeFence(string text)
    {
        var lines = text.Trim().Split('\n');
        return lines.Length > 2 && lines[0].StartsWith("```", StringComparison.Ordinal) && lines[^1].Trim() == "```"
            ? string.Join('\n', lines[1..^1])
            : text;
    }

    /// <summary>Built from the content, so the name of a downloaded file is never used.</summary>
    private static string FileNameFor(ProfileInstallation installation)
    {
        var slug = new StringBuilder();
        foreach (var c in installation.Name.ToLowerInvariant().Take(40))
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }

        var device = installation.Devices[0].ToLowerInvariant().Replace(':', '-');
        var name = slug.ToString().Trim('-');
        return name.Length == 0 || name == device ? $"profile-{device}" : $"{name}-{device}";
    }

    private string FreePath(string name)
    {
        var path = Path.Combine(directory, $"{name}.json");
        for (var i = 2; File.Exists(path); i++)
        {
            path = Path.Combine(directory, $"{name}-{i}.json");
        }

        return path;
    }

    private string[] Paths()
    {
        try
        {
            return Directory.Exists(directory) ? [.. Directory.EnumerateFiles(directory, "*.json").Order()] : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }
}
