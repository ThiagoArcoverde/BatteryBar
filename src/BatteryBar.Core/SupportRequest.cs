using System.Text;
using BatteryBar.Core.Hid;
using BatteryBar.Core.Updates;

namespace BatteryBar.Core;

/// <summary>
/// The text that asks for a new device to be supported. It only describes the chosen device: no serial number,
/// no device path and nothing about the other devices. In English, so that anyone in the project can answer.
/// </summary>
public sealed record SupportRequest(string Title, string Body)
{
    // Windows does not hand longer addresses over to the browser.
    private const int MaxLinkLength = 2000;

    /// <summary>Opens the new issue page, for requests that do not fit in <see cref="Link"/>.</summary>
    public const string BlankLink = ReleaseFeed.RepositoryUrl + "/issues/new";

    /// <param name="model">What the user calls the device. Receivers rarely say it.</param>
    /// <param name="hasProfile">A profile matches the device, which still gives no reading.</param>
    public static SupportRequest For(ConnectedDevice device, string? model, bool hasProfile, string appVersion, string system)
    {
        var brand = Plain(model);
        var name = Plain(device.Name);
        var body = new StringBuilder()
            .Append("**Device:** ").Append(brand.Length > 0 ? brand : "(brand and model)").Append('\n')
            .Append("**Shown as:** ").Append(name).Append('\n')
            .Append("**USB ID:** ").Append(device.UsbId).Append('\n')
            .Append("**BatteryBar:** ").Append(appVersion).Append(", ").Append(system).Append('\n');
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
        return new SupportRequest($"Support device: {(brand.Length > 0 ? brand : name)} ({device.UsbId})", body.ToString());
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

    /// <summary>Without the characters that GitHub reads as formatting, mentions or HTML.</summary>
    private static string Plain(string? text) =>
        PlainText.OneLine(new string((text ?? "").Where(c => !"`*_<>[]()#@|~\\".Contains(c)).ToArray()));
}
