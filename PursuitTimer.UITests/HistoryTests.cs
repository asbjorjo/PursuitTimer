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
    /// The first label in the first history row, the session's start time.
    /// </summary>
    private AppiumElement RowLabel() =>
        Find("HistoryRow").FindElements(MobileBy.ClassName("android.widget.TextView")).FirstOrDefault() ?? Find("HistoryRow");

    private AppiumElement TryFindDelete() =>
        App.FindElements(MobileBy.AndroidUIAutomator("new UiSelector().textMatches(\"(?i)delete\")")).FirstOrDefault();

    /// <summary>
    /// Runs each action until the check passes, and reports which one worked.
    /// </summary>
    private bool TryEach(string what, Action[] actions, Func<bool> check)
    {
        for (int i = 0; i < actions.Length; i++)
        {
            actions[i]();
            if (WaitFor(check, TimeSpan.FromSeconds(4)))
            {
                TestContext.Current.SendDiagnosticMessage($"Way {i + 1} of {actions.Length} worked to {what}.");
                Console.WriteLine($"Way {i + 1} of {actions.Length} worked to {what}.");
                return true;
            }
        }
        return false;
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

        // Newest first, so the first row is the one just archived. Taps work on a
        // device but not yet on the CI emulator, so a few kinds of tap are tried in
        // turn, and the log says which one opened the session.
        Func<bool> opened = () => FindAll("SummarySplit").Count == 4;
        Action[] taps =
        [
            () => Tap(Find("HistoryRow")),
            () => Find("HistoryRow").Click(),
            () => RowLabel().Click(),
            () => App.ExecuteScript("mobile: clickGesture", new Dictionary<string, object> { ["elementId"] = RowLabel().Id }),
        ];

        if (!TryEach("open a session", taps, opened))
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

        AppiumElement delete = null;
        Func<bool> shown = () => (delete = FindAll("HistoryDelete").FirstOrDefault() ?? TryFindDelete()) != null;
        Action[] swipes =
        [
            () => SwipeLeft(Find("HistoryRow")),
            () => App.ExecuteScript("mobile: swipeGesture", new Dictionary<string, object>
            {
                ["elementId"] = Find("HistoryRow").Id,
                ["direction"] = "left",
                ["percent"] = 0.8,
                ["speed"] = 800,
            }),
            () => SwipeLeft(RowLabel()),
        ];

        if (!TryEach("show Delete", swipes, shown)) Fail("No element showing Delete");
        Tap(delete);

        Assert.True(WaitFor(() => FindAll("HistoryRow").Count == before - 1, Timeout));
    }
}
