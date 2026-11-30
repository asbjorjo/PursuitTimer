namespace PursuitTimer.Tests;

public class TextFitHelperTests
{
    [Fact]
    public void WideArea_IsLimitedByHeight()
    {
        // Text 300x100 at size 100 in an 1800x400 area: height allows 4x, width 6x.
        Assert.Equal(360, TextFitHelper.FontSize(300, 100, 100, 1800, 400), 6);
    }

    [Fact]
    public void TallArea_IsLimitedByWidth()
    {
        // Text 300x100 at size 100 in a 400x800 area: width allows 4/3x, height 8x.
        Assert.Equal(120, TextFitHelper.FontSize(300, 100, 100, 400, 800), 6);
    }

    [Theory]
    [InlineData(300, 100, 400, 800)]
    [InlineData(330, 140, 411, 683)]
    [InlineData(330, 140, 683, 411)]
    [InlineData(287.5, 117.2, 1024, 300)]
    public void Result_FitsInsideTheArea(double textWidth, double textHeight, double areaWidth, double areaHeight)
    {
        double size = TextFitHelper.FontSize(textWidth, textHeight, 100, areaWidth, areaHeight);
        double scale = size / 100;

        Assert.True(size > 0);
        Assert.True(textWidth * scale <= areaWidth * TextFitHelper.DefaultFill + 1e-9);
        Assert.True(textHeight * scale <= areaHeight * TextFitHelper.DefaultFill + 1e-9);
    }

    [Fact]
    public void FullFill_UsesTheWholeLimitingSide()
    {
        double size = TextFitHelper.FontSize(330, 140, 100, 411, 683, fill: 1);

        Assert.Equal(411, 330 * size / 100, 6);
    }

    [Fact]
    public void Fill_ScalesTheResult()
    {
        Assert.Equal(400, TextFitHelper.FontSize(100, 50, 100, 400, 1000, fill: 1), 6);
        Assert.Equal(200, TextFitHelper.FontSize(100, 50, 100, 400, 1000, fill: 0.5), 6);
    }

    [Theory]
    [InlineData(0, 100, 100, 400, 800)]
    [InlineData(300, 0, 100, 400, 800)]
    [InlineData(300, 100, 0, 400, 800)]
    [InlineData(300, 100, 100, 0, 800)]
    [InlineData(300, 100, 100, 400, 0)]
    [InlineData(-1, 100, 100, 400, 800)]
    [InlineData(double.NaN, 100, 100, 400, 800)]
    [InlineData(300, 100, 100, double.NaN, 800)]
    [InlineData(300, 100, 100, double.PositiveInfinity, double.PositiveInfinity)]
    public void NothingToFit_ReturnsZero(double textWidth, double textHeight, double reference, double areaWidth, double areaHeight)
    {
        Assert.Equal(0, TextFitHelper.FontSize(textWidth, textHeight, reference, areaWidth, areaHeight));
    }

    [Fact]
    public void OneUnboundedSide_FitsTheOther()
    {
        Assert.Equal(120, TextFitHelper.FontSize(300, 100, 100, 400, double.PositiveInfinity), 6);
    }

    [Fact]
    public void TimingSamples_CoverLabelsAndEveryDigit()
    {
        IReadOnlyList<string> samples = TextFitHelper.TimingSamples("Start ny", "Split");

        Assert.Contains("Start ny", samples);
        Assert.Contains("Split", samples);
        for (char digit = '0'; digit <= '9'; digit++)
        {
            Assert.Contains($"{digit}{digit}.{digit}{digit}", samples);
        }
        Assert.Equal(12, samples.Count);
    }

    [Fact]
    public void TimingSamples_SkipMissingLabels()
    {
        IReadOnlyList<string> samples = TextFitHelper.TimingSamples(null, "");

        Assert.Equal(10, samples.Count);
    }
}
