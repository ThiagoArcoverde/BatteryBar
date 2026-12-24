using System.Drawing;
using System.Text.Json;

namespace BatteryBar.Core.Tests;

public class PercentLayoutTests
{
    private static readonly int[] IconSizes = [16, 20, 24, 28, 32, 40, 48];

    public static TheoryData<int, PercentageSize> SizesAndOptions()
    {
        var data = new TheoryData<int, PercentageSize>();
        foreach (var size in IconSizes)
        foreach (var option in Enum.GetValues<PercentageSize>())
        {
            data.Add(size, option);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(SizesAndOptions))]
    public void Nothing_is_clipped(int iconSize, PercentageSize option)
    {
        foreach (var percent in Enumerable.Range(0, 101).Select(p => (int?)p).Append(null))
        {
            var layout = PercentLayout.Create(iconSize, percent, option);

            Assert.NotEmpty(layout.Digits);
            Assert.All(layout.Digits.Concat(layout.Outline), p => Assert.True(
                p.X >= 0 && p.Y >= 0 && p.X < iconSize && p.Y < iconSize, $"{percent} leaves the icon at {p}"));
            // Overlapping digits or outline pixels would obscure the shape.
            Assert.Equal(layout.Digits.Count, layout.Digits.Distinct().Count());
            Assert.Equal(layout.Outline.Count, layout.Outline.Distinct().Count());
            Assert.Empty(layout.Outline.Intersect(layout.Digits));
        }
    }

    [Theory]
    [InlineData(16)]
    [InlineData(20)]
    [InlineData(24)]
    [InlineData(28)]
    [InlineData(32)]
    [InlineData(40)]
    [InlineData(48)]
    public void Digits_grow_with_the_option(int iconSize)
    {
        foreach (var percent in Enumerable.Range(0, 100))
        {
            var small = Height(PercentLayout.Create(iconSize, percent, PercentageSize.Small));
            var large = Height(PercentLayout.Create(iconSize, percent, PercentageSize.Large));
            var numberOnly = Height(PercentLayout.Create(iconSize, percent, PercentageSize.NumberOnly));

            Assert.True(small < large && large < numberOnly, $"{percent}: {small}, {large}, {numberOnly}");
        }
    }

    [Theory]
    [MemberData(nameof(SizesAndOptions))]
    public void Black_outline_surrounds_digits_without_clipping(int iconSize, PercentageSize option)
    {
        foreach (var percent in new int?[] { 0, 4, 42, 99, 100, null })
        {
            var layout = PercentLayout.Create(iconSize, percent, option);
            var digits = layout.Digits.ToHashSet();
            var outline = layout.Outline.ToHashSet();

            Assert.NotEmpty(outline);
            Assert.Empty(digits.Intersect(outline));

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
                    && !digits.Contains(neighbor))
                {
                    Assert.Contains(neighbor, outline);
                }
            }
        }
    }

    [Fact]
    public void Large_digits_are_at_least_seven_pixels_high() =>
        Assert.True(Height(PercentLayout.Create(16, 42, PercentageSize.Large)) >= 7);

    [Theory]
    [MemberData(nameof(SizesAndOptions))]
    public void Every_digit_has_its_own_shape(int iconSize, PercentageSize option)
    {
        var shapes = Enumerable.Range(0, 10).Select(d => (int?)d).Append(null)
            .Select(d => string.Join(';', PercentLayout.Create(iconSize, d, option).Digits));

        Assert.Equal(11, shapes.Distinct().Count());
    }

    [Theory]
    [InlineData(16, 1)]
    [InlineData(32, 2)]
    public void Small_is_the_3x5_font_in_the_corner(int iconSize, int scale)
    {
        string[] expected =
        [
            "101.111",
            "101.001",
            "111.111",
            "001.100",
            "001.111",
        ];

        var layout = PercentLayout.Create(iconSize, 42, PercentageSize.Small);

        var pixels = new HashSet<Point>(layout.Digits);
        for (var y = 0; y < 5 * scale; y++)
        for (var x = 0; x < 7 * scale; x++)
        {
            var point = new Point(iconSize - 7 * scale - 1 + x, iconSize - 5 * scale - 1 + y);
            Assert.Equal(expected[y / scale][x / scale] == '1', pixels.Contains(point));
        }

        Assert.Equal(expected.Sum(r => r.Count(c => c == '1')) * scale * scale, pixels.Count);
    }

    [Theory]
    [MemberData(nameof(SizesAndOptions))]
    public void Placeholder_looks_the_same_in_every_option(int iconSize, PercentageSize option)
    {
        var layout = PercentLayout.Create(iconSize, null, option);
        var small = PercentLayout.Create(iconSize, null, PercentageSize.Small);

        Assert.True(layout.ShowGlyph);
        Assert.Equal(small.Digits, layout.Digits);
    }

    [Fact]
    public void Only_number_only_drops_the_glyph()
    {
        Assert.True(PercentLayout.Create(16, 42, PercentageSize.Small).ShowGlyph);
        Assert.True(PercentLayout.Create(16, 42, PercentageSize.Large).ShowGlyph);
        Assert.False(PercentLayout.Create(16, 42, PercentageSize.NumberOnly).ShowGlyph);
    }

    [Fact]
    public void Percentage_size_defaults_to_small()
    {
        Assert.Equal(PercentageSize.Small, new AppSettings().PercentageSize);
        Assert.Equal(PercentageSize.Small, JsonSerializer.Deserialize<AppSettings>("{}")!.PercentageSize);
    }

    [Theory]
    [InlineData("\"NumberOnly\"", PercentageSize.NumberOnly)]
    [InlineData("\"large\"", PercentageSize.Large)]
    [InlineData("\"Huge\"", PercentageSize.Small)]
    [InlineData("7", PercentageSize.Small)]
    [InlineData("null", PercentageSize.Small)]
    [InlineData("{}", PercentageSize.Small)]
    public void Invalid_percentage_size_becomes_small_and_keeps_the_other_settings(string json, PercentageSize expected)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(
            $$"""{ "PercentageSize": {{json}}, "DefaultThreshold": 30 }""")!.Normalized();

        Assert.Equal(expected, settings.PercentageSize);
        Assert.Equal(30, settings.DefaultThreshold);
    }

    [Fact]
    public void Percentage_size_is_saved_by_name() =>
        Assert.Contains(
            "\"PercentageSize\":\"Large\"",
            JsonSerializer.Serialize(new AppSettings { PercentageSize = PercentageSize.Large }));

    private static int Height(PercentLayout layout) =>
        layout.Digits.Max(p => p.Y) - layout.Digits.Min(p => p.Y) + 1;
}
