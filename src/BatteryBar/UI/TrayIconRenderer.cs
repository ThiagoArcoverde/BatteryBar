using System.Drawing;
using System.Drawing.Text;
using Microsoft.Win32;
using BatteryBar.Core;
using BatteryBar.Native;

namespace BatteryBar.UI;

/// <summary>
/// Draws a tray icon with the device type glyph and the battery percentage, sized for the current DPI.
/// The glyph is drawn like the system's own tray glyphs; the percentage uses a pixel font so it stays crisp at 16 px.
/// </summary>
internal static class TrayIconRenderer
{
    private static readonly Color Low = Color.FromArgb(0xF0, 0x4A, 0x4A);
    private static readonly Color Medium = Color.FromArgb(0xF5, 0xA5, 0x24);
    private static readonly Color Charging = Color.FromArgb(0x30, 0xC0, 0x6A);

    // The glyph keeps most of the icon; the percentage badge takes the bottom-right corner.
    private const float GlyphScale = 1f;
    private const double EdgeGamma = 0.45;

    private static readonly Lazy<FontFamily?> IconFont = new(() =>
    {
        foreach (var name in new[] { "Segoe Fluent Icons", "Segoe MDL2 Assets" })
        {
            using var probe = new InstalledFontCollection();
            if (probe.Families.Any(f => f.Name == name))
            {
                return new FontFamily(name);
            }
        }

        return null;
    });

    public static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int value && value == 1;
    }

    /// <summary>Glyph from Segoe Fluent Icons / MDL2 Assets for each device type.</summary>
    public static string Glyph(DeviceKind kind) => kind switch
    {
        DeviceKind.Mouse => "\uE962",
        DeviceKind.Keyboard => "\uE765",
        DeviceKind.Headset => "\uE7F6",
        DeviceKind.Controller => "\uE7FC",
        DeviceKind.Speaker => "\uE7F5",
        DeviceKind.Pen => "\uEDC6",
        DeviceKind.Phone => "\uE8EA",
        _ => "\uE772",
    };

    /// <summary>Returns an icon the caller owns; dispose it with <see cref="Release"/>.</summary>
    public static Icon Render(int? percent, BatteryLevel level, bool charging, DeviceKind kind, bool lightTaskbar)
    {
        using var bitmap = RenderBitmap(System.Windows.Forms.SystemInformation.SmallIconSize.Width, percent, level, charging, kind, lightTaskbar);
        return Icon.FromHandle(bitmap.GetHicon());
    }

    internal static Bitmap RenderBitmap(int size, int? percent, BatteryLevel level, bool charging, DeviceKind kind, bool lightTaskbar)
    {
        var foreground = lightTaskbar ? Color.FromArgb(0x1F, 0x1F, 0x1F) : Color.White;
        var accent = charging ? Charging : level switch
        {
            BatteryLevel.Low => Low,
            BatteryLevel.Medium => Medium,
            _ => foreground,
        };

        var bitmap = new Bitmap(size, size);
        using var g = Graphics.FromImage(bitmap);
        g.Clear(Color.Transparent);

        var text = percent?.ToString() ?? "?";
        if (IconFont.Value is { } iconFont)
        {
            // Drawn as hinted text, like the system's own tray glyphs: a path fill puts the thin strokes
            // between pixels and the icon comes out grey and blurry next to the network/volume icons.
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            var em = MathF.Round(size * GlyphScale);
            using var font = new Font(iconFont, em, FontStyle.Regular, GraphicsUnit.Pixel);
            using var brush = new SolidBrush(foreground);

            // Fluent glyphs are designed on their em square: drawn at the origin with em = icon size they
            // land on the pixel grid exactly like the system icons.
            g.DrawString(Glyph(kind), font, brush, 0, 0, StringFormat.GenericTypographic);
            g.Flush();
            Embolden(bitmap, foreground);
        }

        DrawBadge(bitmap, g, text, accent, size);
        return bitmap;
    }

    /// <summary>
    /// GDI+ grayscale antialiasing leaves stroke edges much more transparent than the DirectWrite rendering
    /// of the system tray glyphs, so ours look thinner. A gamma curve on alpha brings the edges up to match.
    /// </summary>
    private static void Embolden(Bitmap bitmap, Color color)
    {
        for (var y = 0; y < bitmap.Height; y++)
        for (var x = 0; x < bitmap.Width; x++)
        {
            var alpha = bitmap.GetPixel(x, y).A;
            if (alpha is > 0 and < 255)
            {
                var boosted = (int)Math.Round(255 * Math.Pow(alpha / 255.0, EdgeGamma));
                bitmap.SetPixel(x, y, Color.FromArgb(boosted, color));
            }
        }
    }

    // 3x5 pixel digits: at 16 px a vector font this small is an unreadable smudge, a pixel font stays crisp.
    private static readonly Dictionary<char, string[]> PixelDigits = new()
    {
        ['0'] = ["111", "101", "101", "101", "111"],
        ['1'] = ["010", "110", "010", "010", "111"],
        ['2'] = ["111", "001", "111", "100", "111"],
        ['3'] = ["111", "001", "111", "001", "111"],
        ['4'] = ["101", "101", "111", "001", "001"],
        ['5'] = ["111", "100", "111", "001", "111"],
        ['6'] = ["111", "100", "111", "101", "111"],
        ['7'] = ["111", "001", "001", "001", "001"],
        ['8'] = ["111", "101", "111", "101", "111"],
        ['9'] = ["111", "101", "111", "001", "111"],
        ['?'] = ["111", "001", "011", "000", "010"],
    };

    /// <summary>The percentage in the bottom-right corner, with a one-pixel transparent gap cut out of the glyph around it.</summary>
    private static void DrawBadge(Bitmap bitmap, Graphics g, string text, Color color, int size)
    {
        var scale = Math.Max(1, size / 16);
        var width = (text.Length * 4 - 1) * scale;
        var left = size - width;
        var top = size - 5 * scale;

        var pixels = new List<Rectangle>();
        for (var c = 0; c < text.Length; c++)
        {
            var rows = PixelDigits.GetValueOrDefault(text[c], PixelDigits['?']);
            for (var y = 0; y < 5; y++)
            for (var x = 0; x < 3; x++)
            {
                if (rows[y][x] == '1')
                {
                    pixels.Add(new Rectangle(left + (c * 4 + x) * scale, top + y * scale, scale, scale));
                }
            }
        }

        g.Flush();
        foreach (var p in pixels)
        {
            for (var y = p.Top - scale; y < p.Bottom + scale; y++)
            for (var x = p.Left - scale; x < p.Right + scale; x++)
            {
                if (x >= 0 && y >= 0 && x < size && y < size)
                {
                    bitmap.SetPixel(x, y, Color.Transparent);
                }
            }
        }

        foreach (var p in pixels)
        {
            for (var y = p.Top; y < p.Bottom; y++)
            for (var x = p.Left; x < p.Right; x++)
            {
                bitmap.SetPixel(x, y, color);
            }
        }
    }

    public static void Release(Icon? icon)
    {
        if (icon is null)
        {
            return;
        }

        var handle = icon.Handle;
        icon.Dispose();
        NativeMethods.DestroyIcon(handle);
    }
}
