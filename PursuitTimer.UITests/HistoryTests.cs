namespace PursuitTimer.UITests;

public class HistoryTests(AppFixture fixture) : AppTest(fixture)
{
    private int HistoryCount()
    {
        Tab("History");
        WaitFor(() => Exists("HistoryRow") || Exists("HistoryEmpty"), Timeout);
        return FindAll("HistoryRow").Count;
    }

    private void ArchiveSession(int splits)
    {
        TakeSplits(splits);
        Tab("Reset");
        Assert.True(WaitFor(() => TimingText == "Start", Timeout));
    }

    [Fact]
    public void Reset_MovesSessionIntoHistory()
    {
        GoIdle();
        int before = HistoryCount();

        Tab("Timing");
        ArchiveSession(2);

        Assert.True(WaitFor(() => HistoryCount() == before + 1, Timeout));
    }

    [Fact]
    public void HistoryTabIsDisabledWhileRunning()
    {
        TakeSplits(1);

        Tab("History");

        // The tab ignores the tap, so the timing page stays.
        Assert.True(Exists("TimingText"));
        Assert.False(Exists("HistoryList"));
    }

    [Fact]
    public void OpeningSession_ShowsItsSplits()
    {
        ArchiveSession(4);
        HistoryCount();

        // Newest first, so the first row is the one just archived.
        Find("HistoryRow").Click();

        Find("SummarySessionStart");
        Assert.True(WaitFor(() => FindAll("SummarySplit").Count == 4, Timeout), $"Found {FindAll("SummarySplit").Count} splits");

        App.Navigate().Back();
        Find("HistoryList");
    }

    [Fact]
    public void SwipeDelete_RemovesSession()
    {
        ArchiveSession(1);
        int before = HistoryCount();
        Assert.True(before > 0);

        App.ExecuteScript("mobile: swipeGesture", new Dictionary<string, object>
        {
            ["elementId"] = Find("HistoryRow").Id,
            ["direction"] = "left",
            ["percent"] = 0.75,
        });
        FindText("Delete").Click();

        Assert.True(WaitFor(() => FindAll("HistoryRow").Count == before - 1, Timeout));
    }
}
