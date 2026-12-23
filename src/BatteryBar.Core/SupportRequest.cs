using System.Text;
using BatteryBar.Core.Hid;
using BatteryBar.Core.Updates;

namespace BatteryBar.Core;

/// <summary>What a device sent during a detection, for a user who chooses to share it.</summary>
/// <param name="Level">What the user saw in the vendor software.</param>
public sealed record SharedReports(int Level, IReadOnlyList<CapturedReport> Reports);

/// <summary>
/// The text that asks for a new device to be supported. It only describes the chosen device: no serial number,
/// no device path and nothing about the other devices. In English, so that anyone in the project can answer.
/// </summary>
public sealed record SupportRequest(string Title, string Body)
{
    // Windows does not hand longer addresses over to the browser.
    private const int MaxLinkLength = 2000;

    // Enough to see how each kind of report looks.
    private const int MaxReportsPerKind = 8;
    private const int MaxReports = 40;

    /// <summary>Opens the new issue page, for requests that do not fit in <see cref="Link"/>.</summary>
    public const string BlankLink = ReleaseFeed.RepositoryUrl + "/issues/new";

    /// <param name="model">What the user calls the device. Receivers rarely say it.</param>
    /// <param name="hasProfile">A profile matches the device, which still gives no reading.</param>
    /// <param name="shared">Only when the user chose to include it.</param>
    public static SupportRequest For(
        ConnectedDevice device, string? model, bool hasProfile, string appVersion, string system, SharedReports? shared = null)
    {
        var brand = Plain(model);
        var name = Plain(device.Name);
        var body = Describe(device, brand, name, appVersion, system);
        if (hasProfile)
        {
            body.Append("**Note:** a profile matches this device, but it gives no reading\n");
        }

        body.Append("\n```\nusage page/usage: in, out, feature bytes\n");
        foreach (var line in device.Collections
                     .OrderBy(c => c.UsagePage).ThenBy(c => c.Usage)
                     .Select(c => $"{c.UsagePage:X4}/{c.Usage:X4}: {c.InputReportLength}, {c.OutputReportLength}, {c.FeatureReportLength}\n"))
        {
            body.Append(line);
        }

        body.Append("```\n");
        if (shared is { Reports.Count: > 0 })
        {
            Append(body, shared);
        }

        return new SupportRequest($"Support device: {(brand.Length > 0 ? brand : name)} ({device.UsbId})", body.ToString());
    }

    /// <summary>Offers a profile that works, so that others with the same device do not have to detect it.</summary>
    /// <param name="levels">The levels at which the user compared it with the vendor software.</param>
    public static SupportRequest ForProfile(
        ConnectedDevice device, string? model, string profile, IReadOnlyList<int> levels, string appVersion, string system)
    {
        var brand = Plain(model);
        var name = Plain(device.Name);
        var body = Describe(device, brand, name, appVersion, system)
            .Append("**Found by:** detection, compared at ").AppendJoin(", ", levels.Select(l => $"{l}%")).Append('\n')
            // A backtick could end the code block. No field of a profile needs one.
            .Append("\n```json\n").Append(profile.Replace('`', '\'').Trim()).Append("\n```\n");
        return new SupportRequest($"Profile: {(brand.Length > 0 ? brand : name)} ({device.UsbId})", body.ToString());
    }

    /// <summary>The new issue page with everything filled in, or null when the request is too long for an address.</summary>
    public string? Link
    {
        get
        {
            var link = $"{BlankLink}?title={Uri.EscapeDataString(Title)}&body={Uri.EscapeDataString(Body)}";
            return link.Length <= MaxLinkLength ? link : null;
        }
    }

    public override string ToString() => $"{Title}\n\n{Body}";

    private static StringBuilder Describe(ConnectedDevice device, string brand, string name, string appVersion, string system) =>
        new StringBuilder()
            .Append("**Device:** ").Append(brand.Length > 0 ? brand : "(brand and model)").Append('\n')
            .Append("**Shown as:** ").Append(name).Append('\n')
            .Append("**USB ID:** ").Append(device.UsbId).Append('\n')
            .Append("**BatteryBar:** ").Append(appVersion).Append(", ").Append(system).Append('\n');

    private static void Append(StringBuilder body, SharedReports shared)
    {
        body.Append("\n**Level in the vendor software:** ").Append(shared.Level).Append("%\n")
            .Append("\n```\nusage page/usage: times x report sent by the device\n");
        foreach (var report in shared.Reports
                     .GroupBy(r => (r.UsagePage, r.Usage, r.Data[0]))
                     .OrderBy(g => g.Key)
                     .SelectMany(g => g.OrderByDescending(r => r.Times).Take(MaxReportsPerKind))
                     .Take(MaxReports))
        {
            body.Append($"{report.UsagePage:X4}/{report.Usage:X4}: {report.Times} x ")
                .AppendJoin(' ', report.Data.Select(b => b.ToString("X2"))).Append('\n');
        }

        body.Append("```\n");
    }

    /// <summary>Without the characters that GitHub reads as formatting, mentions or HTML.</summary>
    private static string Plain(string? text) =>
        PlainText.OneLine(new string((text ?? "").Where(c => !"`*_<>[]()#@|~\\".Contains(c)).ToArray()));
}
