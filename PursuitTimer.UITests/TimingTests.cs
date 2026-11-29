namespace PursuitTimer.UITests;

public class TimingTests(AppFixture fixture) : AppTest(fixture)
{
    [Fact]
    public void FirstTapStarts_LaterTapsShowSplitTime()
    {
        GoIdle();
        Assert.Equal("Start", TimingText);

        TapTiming();
        Assert.True(WaitFor(() => TimingText == "Split", Timeout));
        // While running, the Timing tab becomes Reset.
        FindText("Reset");

        TapTiming();
        Assert.True(WaitFor(() => SplitText().IsMatch(TimingText), Timeout), TimingText);
    }

    [Fact]
    public void Reset_ReturnsToStart()
    {
        TakeSplits(2);

        Tab("Reset");

        Assert.True(WaitFor(() => TimingText == "Start", Timeout));
        FindText("Timing");
    }

    [Fact]
    public void SessionSurvivesRestart()
    {
        TakeSplits(1);
        string before = TimingText;

        App.TerminateApp(App.CurrentPackage);
        App.ActivateApp("me.veloti.pursuittimer");

        Assert.True(WaitFor(() => Exists("TimingText") && TimingText == before, Timeout), $"Expected {before}");
        FindText("Reset");
    }
}
