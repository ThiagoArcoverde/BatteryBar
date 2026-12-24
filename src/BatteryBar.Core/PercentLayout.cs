using System.Drawing;
using System.Globalization;

namespace BatteryBar.Core;

/// <summary>Where the percentage goes in a square tray icon, in whole pixels.</summary>
/// <param name="Digits">Pixels to paint with the level color.</param>
public sealed record PercentLayout(
    IReadOnlyList<Point> Digits,
    IReadOnlyList<Point> Outline,
    bool ShowGlyph)
{
    /// <summary>
    /// Small and Large sit in the bottom-right corner over the glyph; Number only is centered on an empty icon.
    /// A null percentage is the placeholder's "?", which looks the same whatever the setting: a lone enlarged "?"
    /// would not say what the icon is.
    /// </summary>
    public static PercentLayout Create(int iconSize, int? percent, PercentageSize percentageSize)
    {
        var spacing = Math.Max(1, iconSize / 16);
        var text = percent?.ToString(CultureInfo.InvariantCulture) ?? "?";
        DigitFont font;
        if (percent is null)
        {
            percentageSize = PercentageSize.Small;
            font = new DigitFont(3 * spacing, 5 * spacing, spacing, Rounded: false);
        }
        else
        {
            font = FontFor(iconSize, percentageSize);
        }

        // Keep one pixel free on every side for the black outline.
        var availableSize = iconSize - 2;
        var digits = Fit(font, text, availableSize, spacing);

        var height = digits[0].GetLength(1);
        var width = digits.Sum(d => d.GetLength(0)) + spacing * (digits.Length - 1);
        var numberOnly = percentageSize == PercentageSize.NumberOnly;
        var origin = numberOnly
            ? new Point(1 + (availableSize - width) / 2, 1 + (availableSize - height) / 2)
            : new Point(iconSize - width - 1, iconSize - height - 1);

        var pixels = new List<Point>();
        var left = origin.X;
        foreach (var digit in digits)
        {
            for (var y = 0; y < height; y++)
            for (var x = 0; x < digit.GetLength(0); x++)
            {
                if (digit[x, y])
                {
                    pixels.Add(new Point(left + x, origin.Y + y));
                }
            }

            left += digit.GetLength(0) + spacing;
        }

        return new PercentLayout(pixels, BuildOutline(pixels, iconSize), !numberOnly);
    }

    /// <summary>Builds an eight-neighbor black outline around the digit pixels.</summary>
    private static IReadOnlyList<Point> BuildOutline(IReadOnlyCollection<Point> digits, int iconSize)
    {
        var digitPixels = digits.ToHashSet();
        var outline = new HashSet<Point>();

        foreach (var pixel in digits)
        for (var y = -1; y <= 1; y++)
        for (var x = -1; x <= 1; x++)
        {
            if (x == 0 && y == 0)
            {
                continue;
            }

            var neighbor = new Point(pixel.X + x, pixel.Y + y);
            if (neighbor.X >= 0 && neighbor.Y >= 0
                && neighbor.X < iconSize && neighbor.Y < iconSize
                && !digitPixels.Contains(neighbor))
            {
                outline.Add(neighbor);
            }
        }

        return outline.ToArray();
    }

    private static DigitFont FontFor(int iconSize, PercentageSize percentageSize)
    {
        switch (percentageSize)
        {
            case PercentageSize.Large:
            {
                var stroke = Math.Max(1, iconSize / 12);
                var height = Symmetric((iconSize * 7 + 15) / 16, stroke);
                var width = ((iconSize * 7 + 15) / 16 * 5 + 3) / 7;
                return new DigitFont(width, height, stroke, Rounded: true);
            }

            case PercentageSize.NumberOnly:
            {
                var stroke = Math.Max(1, iconSize / 8);
                var width = (iconSize - Math.Max(1, iconSize / 16)) / 2;
                return new DigitFont(width, Symmetric(iconSize * 3 / 4, stroke), stroke, Rounded: true);
            }

            default:
            {
                // Multiples of 16 give the 3x5 font scaled by a whole number.
                var height = iconSize * 5 / 16;
                return new DigitFont((height * 3 + 3) / 5, height, Math.Max(1, iconSize / 16), Rounded: false);
            }
        }
    }

    // Grows the height by one when needed so the upper and lower counters come out equal.
    private static int Symmetric(int height, int stroke) => height + (height - stroke) % 2;

    private static bool[][,] Fit(DigitFont font, string text, int iconSize, int spacing)
    {
        var digits = text.Select(c => font.Draw(c)).ToArray();
        if (digits.Sum(d => d.GetLength(0)) + spacing * (digits.Length - 1) <= iconSize)
        {
            return digits;
        }

        // Only "100" is this long: a narrow "1" leaves the two zeros as wide as they can be.
        var one = font.DrawNarrowOne();
        var rest = text.Length - 1;
        var width = Math.Min(font.Width, (iconSize - one.GetLength(0) - spacing * rest) / rest);
        var narrowed = font with { Width = width, Stroke = Math.Min(font.Stroke, (width - 1) / 2) };
        return [one, .. text.Skip(1).Select(c => narrowed.Draw(c))];
    }
}

/// <summary>
/// Pixel digits built on the target grid from a cell size and a stroke weight, so every icon size gets whole
/// pixels instead of a stretched bitmap. A 3x5 cell with 1 px strokes is the classic tiny font.
/// </summary>
internal readonly record struct DigitFont(int Width, int Height, int Stroke, bool Rounded)
{
    public bool[,] Draw(char character)
    {
        var cell = new bool[Width, Height];
        var middle = (Height - Stroke) / 2;
        var center = (Width - Stroke) / 2;
        var right = Width - Stroke;
        var bottom = Height - Stroke;

        void Fill(int x, int y, int width, int height)
        {
            for (var row = y; row < y + height; row++)
            for (var column = x; column < x + width; column++)
            {
                cell[column, row] = true;
            }
        }

        if (character == '1')
        {
            Fill(center, 0, Stroke, Height);
            Fill(center - Stroke, Stroke, Stroke, Stroke);
            Fill(center - Stroke, bottom, 3 * Stroke, Stroke);
            return cell;
        }

        if (character is < '0' or > '9')
        {
            Fill(0, 0, Width, Stroke);
            Fill(right, 0, Stroke, middle + Stroke);
            Fill(center, middle, Width - center, Stroke);
            Fill(center, middle, Stroke, Math.Max(Stroke, bottom - Stroke - middle));
            Fill(center, bottom, Stroke, Stroke);
            return cell;
        }

        // Seven segments, named clockwise from the top (a) with g in the middle.
        var segments = character switch
        {
            '0' => "abcdef",
            '2' => "abged",
            '3' => "abgcd",
            '4' => "fgbc",
            '5' => "afgcd",
            '6' => "afgedc",
            '7' => "abc",
            '8' => "abcdefg",
            _ => "abfgcd",
        };

        foreach (var segment in segments)
        {
            switch (segment)
            {
                case 'a': Fill(0, 0, Width, Stroke); break;
                case 'b': Fill(right, 0, Stroke, middle + Stroke); break;
                case 'c': Fill(right, middle, Stroke, Height - middle); break;
                case 'd': Fill(0, bottom, Width, Stroke); break;
                case 'e': Fill(0, middle, Stroke, Height - middle); break;
                case 'f': Fill(0, 0, Stroke, middle + Stroke); break;
                default: Fill(0, middle, Width, Stroke); break;
            }
        }

        if (Rounded && Width >= 5 && character is '0' or '6' or '8' or '9')
        {
            Round(cell);
        }

        return cell;
    }

    /// <summary>A "1" without its base, two strokes wide.</summary>
    public bool[,] DrawNarrowOne()
    {
        var cell = new bool[2 * Stroke, Height];
        for (var y = 0; y < Height; y++)
        for (var x = 0; x < 2 * Stroke; x++)
        {
            cell[x, y] = x >= Stroke || (y >= Stroke && y < 2 * Stroke);
        }

        return cell;
    }

    private void Round(bool[,] cell)
    {
        var cut = Math.Max(1, Stroke / 2);
        for (var y = 0; y < cut; y++)
        for (var x = 0; x < cut - y; x++)
        {
            cell[x, y] = false;
            cell[Width - 1 - x, y] = false;
            cell[x, Height - 1 - y] = false;
            cell[Width - 1 - x, Height - 1 - y] = false;
        }
    }
}
