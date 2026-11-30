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
            // The label's left edge is clipped at the list's edge as it slides out,
            // so measure the slide by its right edge.
            int Right() { AppiumElement label = RowLabel(1); return label.Location.X + label.Size.Width; }
            int restRight = Right();
            AppiumElement restRow = FindAll("HistoryRow")[1];
            int rowRight = restRow.Location.X + restRow.Size.Width;
            SwipeLeft(FindAll("HistoryRow")[1], RowLabel(1));

            // Open means the row's content has moved left and come to rest.
            int lastRight = int.MinValue;
            bool open = WaitFor(() =>
            {
                int right = Right();
                bool settled = right == lastRight && right < restRight - 100;
                lastRight = right;
                if (!settled) Thread.Sleep(250);
                return settled;
            }, Timeout);
            int slid = restRight - lastRight;
            where += $" {(touch ? "tap" : "click")}: row slid {slid}px{(open ? "" : " (never settled open)")}";

            AppiumElement delete = null;
            bool shown = WaitFor(() => (delete = FindAll("HistoryDelete").FirstOrDefault()
                ?? App.FindElements(MobileBy.AndroidUIAutomator("new UiSelector().textMatches(\"(?i)delete\")")).FirstOrDefault()) != null, Timeout);
            if (!shown) Fail("No element showing Delete");
            where += $", Delete at {delete.Location} size {delete.Size};";

            // Aim at the middle of the uncovered strip, which may be narrower than
            // the Delete item's own bounds.
            int x = open ? rowRight - slid / 2 : delete.Location.X + delete.Size.Width / 2;
            int y = delete.Location.Y + delete.Size.Height / 2;
            Thread.Sleep(500);
            // Delete is drawn red, so the colour there shows whether it is really uncovered.
            var color = Png.Read(App.GetScreenshot().AsByteArray).Pixel(x, y);
            where += $" aimed at ({x},{y}) colour {color};";

            if (touch) TapAt(x, y);
            else App.ExecuteScript("mobile: clickGesture", new Dictionary<string, object> { ["x"] = x, ["y"] = y });
            if (WaitFor(() => FindAll("HistoryRow").Count == before - 1, TimeSpan.FromSeconds(5))) return;
        }

        Fail($"Session not deleted.{where} rows {FindAll("HistoryRow").Count}, expected {before - 1}");
    }
}
