using static PursuitTimer.Tests.TestData;

namespace PursuitTimer.Tests;

public class SplitColorHelperTests
{
    private static readonly TimingSettings Settings = new(false, Colors.Red, Colors.Lime, Colors.Yellow);

    [Theory]
    [InlineData(12.0, "within")]   // on target
    [InlineData(12.5, "within")]   // at the over tolerance
    [InlineData(12.51, "above")]   // just over it
    [InlineData(11.75, "below")]   // at the under tolerance counts as below
    [InlineData(11.76, "within")]  // just inside it
    [InlineData(11.0, "below")]
    public void WithTarget_UsesTolerances(double lap, string expected)
    {
        TimingSession session = Session(Target(12, over: 0.5, under: 0.25), lap);

        Assert.Equal(ColorFor(expected), SplitColorHelper.Background(session, Settings));
    }

    [Theory]
    [InlineData(12.0, "within")]
    [InlineData(12.01, "above")]
    [InlineData(5.0, "within")]
    public void ZeroUnderTolerance_NeverShowsBelow(double lap, string expected)
    {
        TimingSession session = Session(Target(12), lap);

        Assert.Equal(ColorFor(expected), SplitColorHelper.Background(session, Settings));
    }

    [Theory]
    [InlineData(12.0, 12.5, "above")]  // slower than the previous split
    [InlineData(12.0, 12.0, "within")] // same as the previous split
    [InlineData(12.0, 11.5, "within")] // faster
    public void WithoutTarget_ComparesToPreviousSplit(double first, double second, string expected)
    {
        TimingSession session = Session(null, first, second);

        Assert.Equal(ColorFor(expected), SplitColorHelper.Background(session, Settings));
    }

    [Fact]
    public void WithoutTarget_FirstSplitIsWithin()
    {
        TimingSession session = Session(null, 30);

        Assert.Equal(Settings.Within, SplitColorHelper.Background(session, Settings));
    }

    [Fact]
    public void TargetChangedMidSession_RecolorsLastSplit()
    {
        TimingSession session = Session(Target(12), 13);
        Assert.Equal(Settings.Above, SplitColorHelper.Background(session, Settings));

        session.ChangeTarget(Target(14));

        Assert.Equal(Settings.Within, SplitColorHelper.Background(session, Settings));
    }

    [Fact]
    public void OnlyLastSplitCounts()
    {
        TimingSession session = Session(Target(12, under: 0.5), 15, 11);

        Assert.Equal(Settings.Below, SplitColorHelper.Background(session, Settings));
    }

    [Fact]
    public void CustomColors_AreUsed()
    {
        TimingSettings custom = new(false, Colors.Purple, Colors.Teal, Colors.Orange);

        Assert.Equal(Colors.Purple, SplitColorHelper.Background(Session(Target(12), 13), custom));
        Assert.Equal(Colors.Teal, SplitColorHelper.Background(Session(Target(12), 12), custom));
        Assert.Equal(Colors.Orange, SplitColorHelper.Background(Session(Target(12, under: 0.1), 11), custom));
    }

    [Fact]
    public void Monochrome_IsTransparent()
    {
        TimingSession session = Session(Target(12), 13);
        TimingSettings monochrome = Settings with { Monochrome = true };

        Assert.False(SplitColorHelper.ShowsSplitColor(session, monochrome));
        Assert.Equal(Colors.Transparent, SplitColorHelper.Background(session, monochrome));
    }

    [Fact]
    public void NotStarted_IsTransparent()
    {
        TimingSession session = new() { Target = Target(12) };

        Assert.False(SplitColorHelper.ShowsSplitColor(session, Settings));
        Assert.Equal(Colors.Transparent, SplitColorHelper.Background(session, Settings));
    }

    [Fact]
    public void StartedWithoutSplits_IsTransparent()
    {
        TimingSession session = Session(Target(12));

        Assert.False(SplitColorHelper.ShowsSplitColor(session, Settings));
        Assert.Equal(Colors.Transparent, SplitColorHelper.Background(session, Settings));
    }

    private static Color ColorFor(string state) => state switch
    {
        "above" => Settings.Above,
        "within" => Settings.Within,
        "below" => Settings.Below,
        _ => throw new ArgumentException(state),
    };
}
