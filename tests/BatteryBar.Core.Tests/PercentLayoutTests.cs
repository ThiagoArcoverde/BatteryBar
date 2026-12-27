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
            Assert.All(layout.Digits, p => Assert.True(
                p.X >= 0 && p.Y >= 0 && p.X < iconSize && p.Y < iconSize, $"{percent} leaves the icon at {p}"));
            // Overlapping digits would be the other way to lose part of one.
            Assert.Equal(layout.Digits.Count, layout.Digits.Distinct().Count());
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
    public void Every_percentage_has_its_own_drawing(int iconSize, PercentageSize option)
    {
        foreach (var outline in Enum.GetValues<OutlineStrength>())
        {
            var drawings = Enumerable.Range(0, 101)
                .Select(p => string.Join(';', PercentLayout.Create(iconSize, p, option, outline).Digits));

            Assert.Equal(101, drawings.Distinct().Count());
        }
    }

    [Theory]
    [MemberData(nameof(SizesAndOptions))]
    public void Digits_are_outlined_on_every_side(int iconSize, PercentageSize option)
    {
        var normal = Math.Max(1, iconSize / 16);
        (OutlineStrength Strength, int Thickness)[] outlines =
        [
            (OutlineStrength.None, 0),
            (OutlineStrength.Thin, Math.Max(1, normal / 2)),
            (OutlineStrength.Normal, normal),
            (OutlineStrength.Thick, 2 * normal),
        ];

        foreach (var (strength, thickness) in outlines)
        foreach (var percent in Enumerable.Range(0, 101))
        {
            var layout = PercentLayout.Create(iconSize, percent, option, strength);
            var digits = layout.Digits.ToHashSet();

            var expected = new HashSet<Point>();
            foreach (var digit in digits)
            for (var y = -thickness; y <= thickness; y++)
            for (var x = -thickness; x <= thickness; x++)
            {
                var point = new Point(digit.X + x, digit.Y + y);
                if (point.X >= 0 && point.Y >= 0 && point.X < iconSize && point.Y < iconSize && !digits.Contains(point))
                {
                    expected.Add(point);
                }
            }

            Assert.Equal(layout.Digits.Count, digits.Count);
            Assert.Equal(expected.Count, layout.Outline.Count);
            Assert.True(expected.SetEquals(layout.Outline));

            // "100" may need the whole width, so only its top and bottom are guaranteed.
            var margin = percent < 100 ? thickness : 0;
            Assert.InRange(digits.Min(p => p.Y), thickness, iconSize);
            Assert.InRange(digits.Max(p => p.Y), 0, iconSize - 1 - thickness);
            Assert.InRange(digits.Min(p => p.X), margin, iconSize);
            Assert.InRange(digits.Max(p => p.X), 0, iconSize - 1 - margin);
        }
    }

    [Theory]
    [MemberData(nameof(SizesAndOptions))]
    public void Each_outline_is_heavier_than_the_previous_one(int iconSize, PercentageSize option)
    {
        var weights = Enum.GetValues<OutlineStrength>()
            .Select(s => PercentLayout.Create(iconSize, 42, option, s))
            .Select(l => l.Outline.Count * l.OutlineOpacity)
            .ToArray();

        Assert.Equal(0, weights[0]);
        Assert.Equal(4, weights.Distinct().Count());
        Assert.Equal(weights.Order(), weights);
    }

    [Theory]
    [InlineData(PercentageSize.Small)]
    [InlineData(PercentageSize.Large)]
    public void Outline_does_not_change_the_digits_over_the_glyph(PercentageSize option)
    {
        foreach (var iconSize in IconSizes)
        foreach (var percent in new[] { 7, 42, 100 })
        foreach (var strength in Enum.GetValues<OutlineStrength>())
        {
            Assert.Equal(
                Shape(PercentLayout.Create(iconSize, percent, option)),
                Shape(PercentLayout.Create(iconSize, percent, option, strength)));
        }
    }

    [Fact]
    public void Placeholder_has_no_outline() =>
        Assert.Empty(PercentLayout.Create(16, null, PercentageSize.Large, OutlineStrength.Thick).Outline);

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
            var point = new Point(iconSize - 7 * scale + x, iconSize - 5 * scale + y);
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

    [Theory]
    [InlineData("\"Thin\"", OutlineStrength.Thin)]
    [InlineData("\"thick\"", OutlineStrength.Thick)]
    [InlineData("\"Huge\"", OutlineStrength.None)]
    [InlineData("7", OutlineStrength.None)]
    [InlineData("{}", OutlineStrength.None)]
    [InlineData("null", null)]
    public void Invalid_outline_becomes_none_and_keeps_the_other_settings(string json, OutlineStrength? expected)
    {
        var settings = JsonSerializer.Deserialize<AppSettings>(
            $$"""{ "OutlineStrength": {{json}}, "DefaultThreshold": 30 }""")!.Normalized();

        Assert.Equal(expected, settings.OutlineStrength);
        Assert.Equal(30, settings.DefaultThreshold);
    }

    [Fact]
    public void Only_number_only_is_outlined_until_the_user_picks()
    {
        var settings = JsonSerializer.Deserialize<AppSettings>("{}")!.Normalized();

        Assert.Equal(OutlineStrength.None, settings.EffectiveOutline);
        Assert.Equal(OutlineStrength.None, (settings with { PercentageSize = PercentageSize.Large }).EffectiveOutline);
        Assert.Equal(OutlineStrength.Normal, (settings with { PercentageSize = PercentageSize.NumberOnly }).EffectiveOutline);
    }

    [Theory]
    [InlineData(PercentageSize.Small)]
    [InlineData(PercentageSize.Large)]
    [InlineData(PercentageSize.NumberOnly)]
    public void Picked_outline_applies_to_every_size_and_survives_saving(PercentageSize size)
    {
        foreach (var picked in Enum.GetValues<OutlineStrength>())
        {
            var json = JsonSerializer.Serialize(new AppSettings { PercentageSize = size, OutlineStrength = picked });

            Assert.Contains($"\"OutlineStrength\":\"{picked}\"", json);
            Assert.Equal(picked, JsonSerializer.Deserialize<AppSettings>(json)!.Normalized().EffectiveOutline);
        }
    }

    private static string Shape(PercentLayout layout)
    {
        var (left, top) = (layout.Digits.Min(p => p.X), layout.Digits.Min(p => p.Y));
        return string.Join(';', layout.Digits.Select(p => (p.X - left, p.Y - top)));
    }

    private static int Height(PercentLayout layout) =>
        layout.Digits.Max(p => p.Y) - layout.Digits.Min(p => p.Y) + 1;
}
