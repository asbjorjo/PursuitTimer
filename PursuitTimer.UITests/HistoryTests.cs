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

        if (!WaitFor(() => FindAll("SummarySplit").Count == 4, Timeout))
        {
            Fail($"Expected the archived session's 4 splits, found {FindAll("SummarySplit").Count}");
        }
        Find("SummarySessionStart");

        App.Navigate().Back();
        Find("HistoryList");
    }

    [Fact]
    public void SwipeDelete_RemovesSession()
    {
        ArchiveSession(1);
        int before = HistoryCount();
        Assert.True(before > 0);

        // Drag the row from its right edge to its left edge, slowly enough for the
        // SwipeView to open rather than treat it as a fling.
        AppiumElement row = Find("HistoryRow");
        int y = row.Location.Y + row.Size.Height / 2;
        App.ExecuteScript("mobile: dragGesture", new Dictionary<string, object>
        {
            ["startX"] = row.Location.X + row.Size.Width * 9 / 10,
            ["startY"] = y,
            ["endX"] = row.Location.X + row.Size.Width / 10,
            ["endY"] = y,
            ["speed"] = 1500,
        });

        AppiumElement delete = null;
        if (!WaitFor(() => (delete = FindAll("HistoryDelete").FirstOrDefault()) != null, TimeSpan.FromSeconds(3)))
        {
            delete = FindText("Delete");
        }
        delete.Click();

        Assert.True(WaitFor(() => FindAll("HistoryRow").Count == before - 1, Timeout));
    }
}
