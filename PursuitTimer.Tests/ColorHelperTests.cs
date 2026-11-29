namespace PursuitTimer.Tests;

public class ColorHelperTests
{
    [Theory]
    [InlineData("#FF0000", 1f, 0f, 0f)]
    [InlineData("00ff00", 0f, 1f, 0f)]
    [InlineData("  #0000FF  ", 0f, 0f, 1f)]
    [InlineData("#80aBcD", 128 / 255f, 171 / 255f, 205 / 255f)]
    public void TryParseHex_AcceptsSixDigits(string text, float red, float green, float blue)
    {
        Assert.True(ColorHelper.TryParseHex(text, out Color color));

        Assert.Equal(red, color.Red, 3);
        Assert.Equal(green, color.Green, 3);
        Assert.Equal(blue, color.Blue, 3);
        Assert.Equal(1f, color.Alpha);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("#FFF")]
    [InlineData("#FF00000")]
    [InlineData("#FF000000")]
    [InlineData("#GG0000")]
    [InlineData("red")]
    [InlineData("#FF 000")]
    public void TryParseHex_RejectsAnythingElse(string text)
    {
        Assert.False(ColorHelper.TryParseHex(text, out Color color));
        Assert.Null(color);
    }

    [Fact]
    public void ToHex_RoundTripsThroughTryParseHex()
    {
        Color original = Color.FromRgb(18, 52, 86);

        Assert.True(ColorHelper.TryParseHex(ColorHelper.ToHex(original), out Color parsed));
        Assert.True(ColorHelper.SameColor(original, parsed));
    }

    [Fact]
    public void SameColor_ComparesVisibleValue()
    {
        Assert.True(ColorHelper.SameColor(Colors.Red, Color.FromRgb(255, 0, 0)));
        Assert.False(ColorHelper.SameColor(Colors.Red, Color.FromRgb(254, 0, 0)));
    }

    [Fact]
    public void SameColor_IsFalseForNull()
    {
        Assert.False(ColorHelper.SameColor(null, Colors.Red));
        Assert.False(ColorHelper.SameColor(Colors.Red, null));
        Assert.False(ColorHelper.SameColor(null, null));
    }

    [Fact]
    public void ReadableTextColor_PicksContrastingColor()
    {
        Assert.Equal(Colors.White, ColorHelper.ReadableTextColor(Colors.Black));
        Assert.Equal(Colors.White, ColorHelper.ReadableTextColor(Colors.Purple));
        Assert.Equal(Colors.White, ColorHelper.ReadableTextColor(Colors.Navy));
        Assert.Equal(Colors.Black, ColorHelper.ReadableTextColor(Colors.White));
        Assert.Equal(Colors.Black, ColorHelper.ReadableTextColor(Colors.Lime));
        Assert.Equal(Colors.Black, ColorHelper.ReadableTextColor(Colors.Yellow));
        // Pure red reads better with black text by the WCAG formula.
        Assert.Equal(Colors.Black, ColorHelper.ReadableTextColor(Colors.Red));
    }

    [Fact]
    public void RelativeLuminance_MatchesWcagEnds()
    {
        Assert.Equal(0, ColorHelper.RelativeLuminance(Colors.Black), 5);
        Assert.Equal(1, ColorHelper.RelativeLuminance(Colors.White), 5);
        Assert.Equal(0.2126, ColorHelper.RelativeLuminance(Color.FromRgb(255, 0, 0)), 4);
    }

    [Theory]
    [InlineData(255, 0, 0, 0f, 1f, 1f)]
    [InlineData(0, 255, 0, 1 / 3f, 1f, 1f)]
    [InlineData(0, 0, 255, 2 / 3f, 1f, 1f)]
    [InlineData(255, 255, 0, 1 / 6f, 1f, 1f)]
    [InlineData(255, 0, 255, 5 / 6f, 1f, 1f)]
    [InlineData(128, 128, 128, 0f, 0f, 128 / 255f)]
    [InlineData(0, 0, 0, 0f, 0f, 0f)]
    public void ToHsv_GivesExpectedValues(int r, int g, int b, float hue, float saturation, float value)
    {
        (float h, float s, float v) = ColorHelper.ToHsv(Color.FromRgb(r, g, b));

        Assert.Equal(hue, h, 3);
        Assert.Equal(saturation, s, 3);
        Assert.Equal(value, v, 3);
    }

    [Fact]
    public void ToHsv_HueIsNeverNegative()
    {
        // Red with some blue sits just below 360 degrees.
        (float h, _, _) = ColorHelper.ToHsv(Color.FromRgb(255, 0, 64));

        Assert.InRange(h, 0.9f, 1f);
    }

    [Fact]
    public void FindClash_AllDifferent()
    {
        Assert.Equal(ColorClash.None, ColorHelper.FindClash(Colors.Red, Colors.Lime, Colors.Yellow));
    }

    [Fact]
    public void FindClash_AllSame()
    {
        Assert.Equal(ColorClash.All, ColorHelper.FindClash(Colors.Red, Color.FromRgb(255, 0, 0), Colors.Red));
    }

    [Fact]
    public void FindClash_EachPair()
    {
        Assert.Equal(ColorClash.AboveWithin, ColorHelper.FindClash(Colors.Red, Colors.Red, Colors.Yellow));
        Assert.Equal(ColorClash.AboveBelow, ColorHelper.FindClash(Colors.Red, Colors.Lime, Colors.Red));
        Assert.Equal(ColorClash.WithinBelow, ColorHelper.FindClash(Colors.Red, Colors.Lime, Colors.Lime));
    }

    [Fact]
    public void DefaultSettings_HaveNoClash()
    {
        TimingSettings defaults = TimingSettings.Default;

        Assert.False(defaults.Monochrome);
        Assert.Equal(ColorClash.None, ColorHelper.FindClash(defaults.Above, defaults.Within, defaults.Below));
    }
}
