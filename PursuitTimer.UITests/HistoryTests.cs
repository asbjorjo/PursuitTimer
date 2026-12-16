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
    /// The lap count and total time label of a history row. Taps and swipes aim at
    /// it, and its text tells sessions apart.
    /// </summary>
    private AppiumElement RowLabel(int row = 0)
    {
        AppiumElement element = FindAll("HistoryRow")[row];
        var labels = element.FindElements(MobileBy.ClassName("android.widget.TextView"));
        return labels.FirstOrDefault(label => label.Text.Contains("laps")) ?? labels.LastOrDefault() ?? element;
    }

    /// <summary>All the text of a history row: its start time, laps, total and target.</summary>
    private string RowText(int row) => RowText(FindAll("HistoryRow")[row]);

    private static string RowText(AppiumElement row) => string.Join(" | ",
        row.FindElements(MobileBy.ClassName("android.widget.TextView")).Select(label => label.Text));

    [Fact]
    public void Reset_MovesSessionIntoHistory()
    {
        GoIdle();
        string before = HistoryCount() > 0 ? RowLabel().Text : null;

        Tab("Timing");
        ArchiveSession(2);

        // The list only shows a screenful of rows, so check the newest row rather
        // than counting: it must be a new 2 lap session.
        HistoryCount();
        Assert.True(WaitFor(() => RowLabel().Text is string top && top != before && top.StartsWith("2 laps"), Timeout),
            $"Newest row is {RowLabel().Text}, was {before}");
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
        // Two sessions, and the second, older one is swiped.
        ArchiveSession(1);
        Tab("Timing");
        ArchiveSession(1);
        int before = HistoryCount();
        Assert.True(before >= 2);
        // Rows below the screen scroll in as one goes, so the row count alone
        // can't tell that a row went. Nor can the swiped row's text: earlier tests
        // leave 1 lap sessions with the same time to the millisecond further down.
        // So the rows that followed the swiped one must move up into its place.
        string gone = RowLabel(1).Text;
        string[] following = Enumerable.Range(2, Math.Min(3, before - 2)).Select(RowText).ToArray();
        bool Deleted()
        {
            IReadOnlyList<AppiumElement> rows = FindAll("HistoryRow");
            if (rows.Count == before - 1) return true;
            if (following.Length == 0 || rows.Count < following.Length + 1) return false;
            return following.Select((text, i) => RowText(rows[i + 1]) == text).All(same => same);
        }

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
            if (WaitFor(Deleted, TimeSpan.FromSeconds(5))) return;
        }

        Fail($"Session \"{gone}\" not deleted.{where} rows {FindAll("HistoryRow").Count}");
    }
}
