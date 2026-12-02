using System.Text;
using System.Text.Json;

namespace PursuitTimer.UITests;

/// <summary>
/// Live timing from VeloTime. The replay test gives the Debug build a recorded session
/// (live-replay.json in its data folder), so it needs no account and no network.
/// </summary>
public class LiveTests(AppFixture fixture) : AppTest(fixture)
{
    private const string Rider = "8ebd0000-0000-0000-0000-000000000001";
    private const string Session = "1a2b0000-0000-0000-0000-000000000001";
    private const string Green = "77aa0000-0000-0000-0000-00000000000a";
    private const string Red = "77aa0000-0000-0000-0000-00000000000b";
    private const string Start200 = "77aa0000-0000-0000-0000-00000000000c";

    [Fact]
    public void LiveOn_SignedOut_OffersSignIn()
    {
        GoIdle();
        Tab("Settings");

        AppiumElement live = ScrollTo("LiveSwitch");
        Assert.NotEqual("true", live.GetAttribute("checked"));
        Assert.False(Exists("LiveSignInButton"));

        live.Click();
        ScrollTo("LiveSignInButton");
        ScrollTo("LiveSplitPicker");

        // Cancel keeps live timing off.
        Find("CancelButton").Click();
        Find("TimingText");
        Assert.False(Exists("LiveBadge"));
    }

    [Fact]
    public void Replay_ShowsHalfLapsFromVeloTime()
    {
        WriteReplay();
        try
        {
            Restart();
            Tab("Settings");
            ScrollTo("LiveSwitch").Click();
            Assert.Contains("Replay rider", ScrollTo("LiveSignedInText").Text);
            Find("SaveButton").Click();

            // Pursuit lines: green 0, red 9.1, green 17.5, red 26.62 give 9.10, 8.40, 9.12.
            // The 200 m loop is passed too, so every point would end on 3.38 instead.
            Assert.True(WaitFor(() => Exists("TimingText") && TimingText == "09.12", TimeSpan.FromSeconds(20)), $"Timing shows {TimingText}");
            Assert.True(WaitFor(() => Find("LiveStatusText").Text == "Live", Timeout), Find("LiveStatusText").Text);

            // Taps don't split in live mode, and the tabs stay open.
            TapTiming();
            Assert.Equal("09.12", TimingText);
            Tab("Summary");
            Assert.True(WaitFor(() => FindAll("SummarySplit").Count == 3, Timeout), $"Found {FindAll("SummarySplit").Count} splits");
            FindText("00:08.400");
            Tab("Timing");
        }
        finally
        {
            TurnLiveOff();
            RemoveReplay();
            Restart();
        }
    }

    private void TurnLiveOff()
    {
        if (!Exists("TimingText")) Tab("Timing");
        Tab("Settings");
        AppiumElement live = ScrollTo("LiveSwitch");
        if (live.GetAttribute("checked") == "true") live.Click();
        Find("SaveButton").Click();
        Find("TimingText");
    }

    /// <summary>Scrolls the settings until the element shows.</summary>
    private AppiumElement ScrollTo(string automationId)
    {
        if (!Exists(automationId))
        {
            App.FindElements(MobileBy.AndroidUIAutomator(
                $"new UiScrollable(new UiSelector().scrollable(true)).scrollIntoView(new UiSelector().resourceIdMatches(\"(.*:id/)?{automationId}\"))"));
        }
        return Find(automationId);
    }

    private void Restart()
    {
        App.TerminateApp(AppFixture.Package);
        App.ActivateApp(AppFixture.Package);
        Find("TimingText");
    }

    private void WriteReplay()
    {
        string summary = $$"""{"id":"{{Session}}","facilityId":"00000000-0000-0000-0000-000000000000","timeStart":"2026-12-01T18:00:00+00:00","timeEnd":"2026-12-01T18:00:30+00:00","timeOnTrack":"00:00:30","movingTime":"00:00:30","distanceMetres":312.5,"averageSpeed":10.4,"maxSpeed":11.2,"validEntryCount":0,"items":[]}""";

        StringBuilder stream = new();
        stream.Append("event: session\ndata: ").Append($$"""{"riderId":"{{Rider}}","session":{{summary}}}""").Append("\n\n");

        // green, red, 200 m start, green, red, 200 m start
        (string Point, double Seconds)[] passings = [(Green, 0), (Red, 9.1), (Start200, 12), (Green, 17.5), (Red, 26.62), (Start200, 30)];
        DateTimeOffset t0 = new(2026, 12, 1, 18, 0, 0, TimeSpan.Zero);
        for (int i = 1; i < passings.Length; i++)
        {
            DateTimeOffset start = t0.AddSeconds(passings[i - 1].Seconds);
            DateTimeOffset end = t0.AddSeconds(passings[i].Seconds);
            string sample = JsonSerializer.Serialize(new Dictionary<string, object>
            {
                ["id"] = $"5a5a0000-0000-0000-0000-{i:D12}",
                ["riderId"] = Rider,
                ["sessionId"] = Session,
                ["coursePointStartId"] = passings[i - 1].Point,
                ["coursePointEndId"] = passings[i].Point,
                ["timeStart"] = start,
                ["timeEnd"] = end,
                ["duration"] = (end - start).ToString("c"),
                ["distanceMetres"] = 62.5,
                ["speed"] = 10,
                ["closedLoopDistanceMetres"] = 250,
            });
            stream.Append("event: sample\nid: ").Append(end.UtcDateTime.ToString("O")).Append("\ndata: ").Append(sample).Append("\n\n");
        }

        string replay = JsonSerializer.Serialize(new Dictionary<string, object>
        {
            ["stream"] = stream.ToString(),
            ["points"] = new Dictionary<string, string> { [Green] = "Green line", [Red] = "Red line", [Start200] = "200m start" },
            ["riders"] = Array.Empty<object>(),
        });

        App.ExecuteScript("mobile: pushFile", new Dictionary<string, object>
        {
            ["remotePath"] = $"@{AppFixture.Package}/files/live-replay.json",
            ["payload"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(replay)),
        });
    }

    private static void RemoveReplay()
    {
        try
        {
            using System.Diagnostics.Process adb = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("adb")
            {
                ArgumentList = { "shell", "run-as", AppFixture.Package, "rm", "-f", "files/live-replay.json" },
                RedirectStandardOutput = true,
                RedirectStandardError = true,
            });
            adb.WaitForExit(10_000);
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.WriteLine($"Could not remove the live replay: {ex.Message}");
        }
    }
}
