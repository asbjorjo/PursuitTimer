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
        ScrollTo("LiveTrackPicker");
        ScrollTo("LiveLapPicker");
        ScrollTo("LiveNoTrackText");

        // Cancel keeps live timing off.
        Find("CancelButton").Click();
        Find("TimingText");
        Assert.False(Exists("LiveBadge"));
    }

    [Fact]
    public void Replay_ShowsLapsAtTheGreenLineFromVeloTime()
    {
        WriteReplay();
        try
        {
            Restart();
            Tab("Settings");
            ScrollTo("LiveSwitch").Click();
            Assert.Contains("Replay rider", ScrollTo("LiveSignedInText").Text);
            Find("SaveButton").Click();

            // The lap before live timing started isn't shown. From green 0, the lap to green 17.5
            // is a split, and the red line at 26.62 shows the time since green: 9.12.
            Assert.True(WaitFor(() => Exists("TimingText") && TimingText == "09.12", TimeSpan.FromSeconds(20)), $"Timing shows {TimingText}");
            Assert.True(WaitFor(() => Find("LiveStatusText").Text == "Live", Timeout), Find("LiveStatusText").Text);

            // Taps don't split in live mode, and the tabs stay open.
            TapTiming();
            Assert.Equal("09.12", TimingText);
            Tab("Summary");
            Assert.True(WaitFor(() => FindAll("SummarySplit").Count == 1, Timeout), $"Found {FindAll("SummarySplit").Count} splits");
            FindText("00:17.500");
            Tab("Timing");

            // The session showed the track's points: the red line and the 200 m start can show
            // intermediates; the green line gives laps.
            Tab("Settings");
            ScrollTo("LiveLapPicker");
            ScrollTo("LiveIntermediateSwitch");
            Assert.True(WaitFor(() => FindAll("LiveIntermediateSwitch").Count == 2, Timeout), $"Found {FindAll("LiveIntermediateSwitch").Count} intermediates");
            Assert.False(Exists("LiveNoTrackText"));
            Assert.Contains("1", Find("LiveTracksStatus").Text);
            Find("CancelButton").Click();
            Find("TimingText");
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
        string summary = $$"""{"id":"{{Session}}","facilityId":"fa010000-0000-0000-0000-000000000001","timeStart":"2026-12-01T18:00:00+00:00","timeEnd":"2026-12-01T18:00:30+00:00","timeOnTrack":"00:00:30","movingTime":"00:00:30","distanceMetres":312.5,"averageSpeed":10.4,"maxSpeed":11.2,"validEntryCount":0,"items":[]}""";

        StringBuilder stream = new();
        stream.Append("event: session\ndata: ").Append($$"""{"riderId":"{{Rider}}","session":{{summary}}}""").Append("\n\n");

        // A lap before live timing starts (up to the 200 m start at -8 s), then green, red,
        // 200 m start, green, red.
        (string Point, double Seconds)[] passings =
            [(Green, -20), (Red, -11), (Start200, -8), (Green, 0), (Red, 9.1), (Start200, 12), (Green, 17.5), (Red, 26.62)];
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
            ["latest"] = t0.AddSeconds(-8),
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
