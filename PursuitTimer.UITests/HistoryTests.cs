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

    /// <summary>
    /// The lap count label of a history row. The first row starts under the status
    /// bar, where Android takes touches for itself, so taps and swipes aim at this
    /// lower label instead of the row's middle.
    /// </summary>
    private AppiumElement RowLabel(int row = 0)
    {
        AppiumElement element = FindAll("HistoryRow")[row];
        return element.FindElements(MobileBy.ClassName("android.widget.TextView")).LastOrDefault() ?? element;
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
        Find("HistoryRow");
        RowLabel().Click();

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
        // Two sessions, so the second row, clear of the status bar, can be swiped.
        ArchiveSession(1);
        Tab("Timing");
        ArchiveSession(1);
        int before = HistoryCount();
        Assert.True(before >= 2);

        // On a device the row must be dragged far and let go before it stays open,
        // and Delete only works once it has. A short drag springs back, and a tap
        // that misses closes the row again, so each try starts with a fresh swipe.
        string where = "";
        foreach (bool touch in new[] { true, false })
        {
            int restX = RowLabel(1).Location.X;
            SwipeLeft(FindAll("HistoryRow")[1], RowLabel(1));

            // Open means the row's content has moved left and come to rest.
            int lastX = int.MinValue;
            bool open = WaitFor(() =>
            {
                int x = RowLabel(1).Location.X;
                bool settled = x == lastX && x < restX - 100;
                lastX = x;
                if (!settled) Thread.Sleep(250);
                return settled;
            }, Timeout);
            // Accessibility bounds may not follow the slide, so try Delete either way.
            where += $" {(touch ? "tap" : "click")}: row label from x {restX} to {lastX}{(open ? "" : " (never settled open)")}";

            AppiumElement delete = null;
            bool shown = WaitFor(() => (delete = FindAll("HistoryDelete").FirstOrDefault()
                ?? App.FindElements(MobileBy.AndroidUIAutomator("new UiSelector().textMatches(\"(?i)delete\")")).FirstOrDefault()) != null, Timeout);
            if (!shown) Fail("No element showing Delete");
            where += $", Delete at {delete.Location} size {delete.Size};";

            if (touch) Tap(delete); else delete.Click();
            if (WaitFor(() => FindAll("HistoryRow").Count == before - 1, TimeSpan.FromSeconds(5))) return;
        }

        Fail($"Session not deleted.{where} rows {FindAll("HistoryRow").Count}, expected {before - 1}");
    }
}
