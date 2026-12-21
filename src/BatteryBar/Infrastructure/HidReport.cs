using System.Text;
using BatteryBar.Native;

namespace BatteryBar.Infrastructure;

/// <summary>Writes the connected HID collections to a text file users can attach to a "support my device" issue.</summary>
internal static class HidReport
{
    public static string Write(string path)
    {
        var text = new StringBuilder()
            .AppendLine($"BatteryBar HID report - {DateTimeOffset.Now:yyyy-MM-dd HH:mm}")
            .AppendLine($"Windows {Environment.OSVersion.Version}")
            .AppendLine()
            .AppendLine("VID:PID    UsagePage/Usage  In  Out  Feat  Product");

        foreach (var c in HidDevices.Enumerate().OrderBy(c => c.VendorId).ThenBy(c => c.ProductId).ThenBy(c => c.UsagePage))
        {
            text.AppendLine($"{c.VendorId:X4}:{c.ProductId:X4}  {c.UsagePage:X4}/{c.Usage:X4}        {c.InputReportLength,3} {c.OutputReportLength,4} {c.FeatureReportLength,5}  {c.Product}");
        }

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text.ToString());
        return path;
    }
}
