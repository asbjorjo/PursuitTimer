namespace PursuitTimer.Tests;

public class SmallPiecesTests
{
    [Fact]
    public void Sum_AddsTimeSpans()
    {
        TimeSpan[] spans = [TimeSpan.FromSeconds(1.5), TimeSpan.FromSeconds(2), TimeSpan.FromMilliseconds(250)];

        Assert.Equal(TimeSpan.FromSeconds(3.75), spans.Sum());
    }

    [Fact]
    public void Sum_OfNothingIsZero()
    {
        Assert.Equal(TimeSpan.Zero, Array.Empty<TimeSpan>().Sum());
    }

    [Theory]
    [InlineData(0, 0, 12, 345, "00:12.345")]
    [InlineData(0, 59, 59, 999, "59:59.999")]
    [InlineData(1, 0, 0, 0, "1:00:00.000")]
    [InlineData(2, 5, 7, 80, "2:05:07.080")]
    [InlineData(26, 1, 2, 3, "26:01:02.003")]
    public void SessionSummary_TotalText(int hours, int minutes, int seconds, int ms, string expected)
    {
        SessionSummary summary = new("id", DateTime.UtcNow, 1, new TimeSpan(0, hours, minutes, seconds, ms), TimeSpan.Zero);

        Assert.Equal(expected, summary.TotalText);
    }

    [Fact]
    public void SessionSummary_HasTarget()
    {
        Assert.False(new SessionSummary("id", DateTime.UtcNow, 1, TimeSpan.Zero, TimeSpan.Zero).HasTarget);
        Assert.True(new SessionSummary("id", DateTime.UtcNow, 1, TimeSpan.Zero, TimeSpan.FromSeconds(12)).HasTarget);
    }

    [Fact]
    public void RetentionOption_ShowsLabel()
    {
        Assert.Equal("Forever", new RetentionOption(0, "Forever").ToString());
    }
}
