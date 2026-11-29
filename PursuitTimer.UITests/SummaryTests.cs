namespace PursuitTimer.UITests;

public class SummaryTests(AppFixture fixture) : AppTest(fixture)
{
    [Fact]
    public void Summary_ListsLiveSplits()
    {
        TakeSplits(3);

        Tab("Summary");

        Assert.True(WaitFor(() => FindAll("SummarySplit").Count == 3, Timeout), $"Found {FindAll("SummarySplit").Count} splits");
        Assert.Matches(@"^\d{2}:\d{2}\.\d{3}$", Find("SummaryTotal").Text);
        // The live session has no start time header.
        Assert.False(Exists("SummarySessionStart"));
    }
}
