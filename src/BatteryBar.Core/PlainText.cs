namespace BatteryBar.Core;

/// <summary>Text that comes from a device or from the user, made safe to show in one line.</summary>
public static class PlainText
{
    public static string OneLine(string? text, int maxLength = 100)
    {
        var words = new string((text ?? "").Select(c => char.IsControl(c) ? ' ' : c).ToArray())
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var line = string.Join(' ', words);
        return line.Length <= maxLength ? line : line[..maxLength].TrimEnd();
    }
}
