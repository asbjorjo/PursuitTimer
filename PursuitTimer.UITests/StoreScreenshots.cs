using System.Diagnostics;
using System.Text.Json;
using System.Xml.Linq;
using OpenQA.Selenium.Appium.Enums;
using PursuitTimer.Models;
using PursuitTimer.Storage;

namespace PursuitTimer.UITests;

/// <summary>
/// Takes the store screenshots, not a test. Runs only when PURSUITTIMER_SCREENSHOTS
/// names the folder to save them in, in the locale PURSUITTIMER_UITEST_LOCALE names.
/// Loads believable sessions into the app as files, so no timing has to happen live,
/// then visits each screen. See README.md.
/// </summary>
public class StoreScreenshots(AppFixture fixture) : AppTest(fixture)
{
    private static readonly string Folder = Environment.GetEnvironmentVariable("PURSUITTIMER_SCREENSHOTS");

    [Fact]
    public void TakeStoreScreenshots()
    {
        Assert.SkipWhen(string.IsNullOrEmpty(Folder), "Set PURSUITTIMER_SCREENSHOTS to take the store screenshots.");
        Directory.CreateDirectory(Folder);

        Strings strings = Strings.For(AppFixture.Locale);
        StatusBar.Enter();
        try
        {
            GoIdle();
            Turn(ScreenOrientation.Portrait);

            // The target in Settings, typed as a person would, so Settings shows it too.
            Tab(strings["Setup"]);
            SetEntry("TargetEntry", "16.00");
            SetEntry("ToleranceUnderEntry", "0.20");
            SetEntry("ToleranceOverEntry", "0.30");
            Find("SaveButton").Click();
            Find("TimingText");

            // A 4 km pursuit on a 250 m track, ten laps in, last lap on target.
            Load(ScreenshotSessions.History(), ScreenshotSessions.Live(lastLapOnTarget: true));
            Turn(ScreenOrientation.Landscape);
            WaitForTiming("16.02");
            Save("01-timing-on-target");

            // The same ride a lap later, when the rider faded.
            Load([], ScreenshotSessions.Live(lastLapOnTarget: false));
            Turn(ScreenOrientation.Landscape);
            WaitForTiming("16.41");
            Save("02-timing-too-slow");

            Turn(ScreenOrientation.Portrait);
            Tab(strings["Summary"]);
            Find("SummaryTotal");
            Save("03-summary");

            Tab(strings["History"]);
            Assert.True(WaitFor(() => FindAll("HistoryRow").Count >= 3, Timeout), "History did not list the sessions");
            Save("04-history");

            Tab(strings["Setup"]);
            Find("TargetEntry");
            HideKeyboard();
            Save("05-settings");
            Find("CancelButton").Click();
        }
        finally
        {
            StatusBar.Exit();
        }
    }

    /// <summary>
    /// Writes sessions into the app's files while it is closed, then opens it, so it
    /// reads them as it would after a restart.
    /// </summary>
    private void Load(IEnumerable<TimingSession> history, TimingSession live)
    {
        App.TerminateApp(AppFixture.Package);

        foreach (TimingSession session in history)
        {
            Push($"files/sessions/{SessionHistoryStore.IdFor(session)}.json", session);
        }
        Push("files/timingsession.json", live);

        App.ActivateApp(AppFixture.Package);
        Find("TimingText");
    }

    /// <summary>
    /// A file in the app's private folder. Appium reaches it with run-as, which a
    /// debug build allows.
    /// </summary>
    private void Push(string path, TimingSession session)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(session);
        App.ExecuteScript("mobile: pushFile", new Dictionary<string, object>
        {
            ["remotePath"] = $"@{AppFixture.Package}/{path}",
            ["payload"] = Convert.ToBase64String(json),
        });
    }

    private void WaitForTiming(string text)
    {
        if (!WaitFor(() => TimingText == text, Timeout)) Fail($"The timing page shows {TimingText}, not {text}");
    }

    /// <summary>
    /// Turns the device and waits until the window has turned.
    /// </summary>
    private void Turn(ScreenOrientation orientation)
    {
        if (App.Orientation != orientation) App.Orientation = orientation;

        bool landscape = orientation == ScreenOrientation.Landscape;
        bool turned = WaitFor(() =>
        {
            System.Drawing.Size size = App.Manage().Window.Size;
            return size.Width > size.Height == landscape;
        }, Timeout);
        if (!turned) Fail($"The screen did not turn to {orientation}");
    }

    private void Save(string name)
    {
        // Let the page settle: layout, text fitting and the tab change animation.
        Thread.Sleep(1500);
        File.WriteAllBytes(Path.Combine(Folder, name + ".png"), App.GetScreenshot().AsByteArray);
    }

    /// <summary>
    /// The app's strings in one language, read from its resource files, which are
    /// copied next to the tests. Norwegian is the app's default language.
    /// </summary>
    private sealed class Strings
    {
        private readonly Dictionary<string, string> _values;

        private Strings(Dictionary<string, string> values) => _values = values;

        public string this[string name] => _values[name];

        public static Strings For(string locale)
        {
            string language = locale.Split('-')[0];
            string folder = Path.Combine(AppContext.BaseDirectory, "Strings");
            string file = Path.Combine(folder, $"AppResources.{language}.resx");
            if (!File.Exists(file)) file = Path.Combine(folder, "AppResources.resx");

            return new(XDocument.Load(file).Root
                .Elements("data")
                .ToDictionary(x => (string)x.Attribute("name"), x => (string)x.Element("value")));
        }
    }

    /// <summary>
    /// Android's demo mode: a fixed clock, full battery and signal, and no
    /// notification icons. Best effort; without adb the real status bar shows.
    /// </summary>
    private static class StatusBar
    {
        public static void Enter()
        {
            Adb("shell", "settings", "put", "global", "sysui_demo_allowed", "1");
            Demo("enter");
            Demo("clock", "-e", "hhmm", "0941");
            Demo("battery", "-e", "level", "100", "-e", "plugged", "false");
            Demo("network", "-e", "wifi", "show", "-e", "level", "4");
            Demo("network", "-e", "mobile", "show", "-e", "datatype", "none", "-e", "level", "4");
            Demo("notifications", "-e", "visible", "false");
        }

        public static void Exit() => Demo("exit");

        private static void Demo(string command, params string[] extras) =>
            Adb(["shell", "am", "broadcast", "-a", "com.android.systemui.demo", "-e", "command", command, .. extras]);

        private static void Adb(params string[] args)
        {
            try
            {
                ProcessStartInfo info = new("adb") { RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string arg in args) info.ArgumentList.Add(arg);
                using Process adb = Process.Start(info);
                adb.WaitForExit(10_000);
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Console.WriteLine($"Could not run adb for the status bar: {ex.Message}");
            }
        }
    }
}
