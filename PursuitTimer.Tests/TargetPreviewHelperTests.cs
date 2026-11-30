namespace PursuitTimer.Tests;

public class TargetPreviewHelperTests
{
    [Fact]
    public void WithinRange_SpansBothTolerances()
    {
        (double low, double high) = TargetPreviewHelper.WithinRange(10, 0.2, 0.3);

        Assert.Equal(9.8, low, 6);
        Assert.Equal(10.3, high, 6);
    }

    [Fact]
    public void WithinRange_NeverGoesBelowZero()
    {
        (double low, _) = TargetPreviewHelper.WithinRange(0.5, 1, 0);

        Assert.Equal(0, low);
    }

    [Fact]
    public void Samples_SitOutsideTheRangeAndAtTheTarget()
    {
        (double under, double within, double over) = TargetPreviewHelper.Samples(10, 0.2, 0.3);

        Assert.Equal(9.6, under, 6);
        Assert.Equal(10, within, 6);
        Assert.Equal(10.5, over, 6);
    }

    [Fact]
    public void Samples_UnderNeverGoesBelowZero()
    {
        (double under, _, _) = TargetPreviewHelper.Samples(0.1, 0, 0);

        Assert.Equal(0, under);
    }
}
