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
    protected override bool RunsOnIOS => true;

    private static readonly string Folder = Environment.GetEnvironmentVariable("PURSUITTIMER_SCREENSHOTS");

    // Put before each file name, such as iPhone-, where devices share a folder.
    private static readonly string Prefix = Environment.GetEnvironmentVariable("PURSUITTIMER_SCREENSHOT_PREFIX") ?? "";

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

            // The target, so Settings shows it too.
            if (IsIOS)
            {
                // XCUITest types through the keyboard, and the Norwegian number pad has
                // no full stop, so the settings are written straight into the app's
                // preferences. The app reads them when Load starts it again.
                App.TerminateApp(AppFixture.Package);
                WriteIOSPreference("TimingTarget", 16.00);
                WriteIOSPreference("TimingToleranceUnder", 0.20);
                WriteIOSPreference("TimingToleranceOver", 0.30);
            }
            else
            {
                // Typed as a person would.
                Open(strings["Setup"], "TargetEntry");
                SetEntry("TargetEntry", "16.00");
                SetEntry("ToleranceUnderEntry", "0.20");
                SetEntry("ToleranceOverEntry", "0.30");
                Find("SaveButton").Click();
                Find("TimingText");
            }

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
            Open(strings["Summary"], "SummaryTotal");
            Save("03-summary");

            // History and Settings are disabled while a session runs. Resetting, by
            // tapping the Timing tab again, files the ride into History.
            Open(strings["Timing"], "TimingText");
            Tab(strings["Reset"]);
            WaitForTiming(strings["Start"]);

            Open(strings["History"], "HistoryRow");
            if (!WaitFor(() => FindAll("HistoryRow").Count >= 3, Timeout)) Fail("History did not list the sessions");
            Save("04-history");

            Open(strings["Setup"], "TargetEntry");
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
    /// Taps a tab until the page shows the element with the given AutomationId. A
    /// single tap right after another page opened is sometimes lost.
    /// </summary>
    private void Open(string tab, string automationId)
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            Tab(tab);
            if (WaitFor(() => Exists(automationId), TimeSpan.FromSeconds(5))) return;
        }

        Fail($"Tab {tab} did not show {automationId}");
    }

    /// <summary>
    /// Writes sessions into the app's files while it is closed, then opens it, so it
    /// reads them as it would after a restart.
    /// </summary>
    private void Load(IEnumerable<TimingSession> history, TimingSession live)
    {
        App.TerminateApp(AppFixture.Package);

        if (IsIOS)
        {
            // The app's data folder is Library in its container on iOS.
            foreach (TimingSession session in history)
            {
                Push($"@{AppFixture.Package}:data/Library/sessions/{SessionHistoryStore.IdFor(session)}.json", session);
            }
            Push($"@{AppFixture.Package}:data/Library/timingsession.json", live);

            // Launched with the language arguments again, which a plain activate drops.
            App.ExecuteScript("mobile: launchApp", new Dictionary<string, object>
            {
                ["bundleId"] = AppFixture.Package,
                ["arguments"] = AppFixture.IOSLaunchArguments,
            });
            Find("TimingText");
            return;
        }

        // Appium can write straight into files/, but a folder it makes there is not
        // writable for it. So history files go into files/ and the app's own user
        // moves them into the sessions folder.
        List<string> names = [];
        foreach (TimingSession session in history)
        {
            string name = SessionHistoryStore.IdFor(session) + ".json";
            Push($"@{AppFixture.Package}/files/{name}", session);
            names.Add(name);
        }
        if (names.Count > 0)
        {
            StatusBar.Adb("shell", "run-as", AppFixture.Package, "mkdir", "-p", "files/sessions");
            foreach (string name in names)
            {
                StatusBar.Adb("shell", "run-as", AppFixture.Package, "mv", "-f", "files/" + name, "files/sessions/" + name);
            }
        }
        Push($"@{AppFixture.Package}/files/timingsession.json", live);

        App.ActivateApp(AppFixture.Package);
        Find("TimingText");
    }

    /// <summary>
    /// A file in the app's private folder. On Android Appium reaches it with run-as,
    /// which a debug build allows; on the iOS simulator it writes into the container.
    /// </summary>
    private void Push(string remotePath, TimingSession session)
    {
        byte[] json = JsonSerializer.SerializeToUtf8Bytes(session);
        App.ExecuteScript("mobile: pushFile", new Dictionary<string, object>
        {
            ["remotePath"] = remotePath,
            ["payload"] = Convert.ToBase64String(json),
        });
    }

    /// <summary>
    /// Writes a number into the app's preferences on the simulator, where MAUI keeps
    /// them in the standard user defaults under the same key.
    /// </summary>
    private void WriteIOSPreference(string key, double value)
    {
        string udid = Environment.GetEnvironmentVariable("PURSUITTIMER_IOS_UDID");
        ProcessStartInfo info = new("xcrun") { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (string arg in new[] { "simctl", "spawn", udid, "defaults", "write", AppFixture.Package, key, "-float",
                     value.ToString(System.Globalization.CultureInfo.InvariantCulture) })
        {
            info.ArgumentList.Add(arg);
        }

        using Process xcrun = Process.Start(info);
        string error = xcrun.StandardError.ReadToEnd();
        xcrun.WaitForExit(30_000);
        if (xcrun.ExitCode != 0) Fail($"Could not write the preference {key}: {error}");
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
        bool landscape = orientation == ScreenOrientation.Landscape;
        bool Turned()
        {
            System.Drawing.Size size = App.Manage().Window.Size;
            return size.Width > size.Height == landscape;
        }

        if (Turned()) return;

        try
        {
            App.Orientation = orientation;
        }
        catch (WebDriverException)
        {
            // Tried below through adb.
        }
        if (WaitFor(Turned, TimeSpan.FromSeconds(IsIOS ? 10 : 3))) return;
        if (IsIOS) Fail($"The screen did not turn to {orientation}");

        // Appium's portrait is the device's natural rotation, which is landscape on
        // a tablet such as the Pixel Tablet. Try the other rotations through adb.
        StatusBar.Adb("shell", "settings", "put", "system", "accelerometer_rotation", "0");
        foreach (string rotation in new[] { "1", "3", "0", "2" })
        {
            StatusBar.Adb("shell", "settings", "put", "system", "user_rotation", rotation);
            if (WaitFor(Turned, TimeSpan.FromSeconds(3))) return;
        }

        Fail($"The screen did not turn to {orientation}");
    }

    private void Save(string name)
    {
        // Let the page settle: layout, text fitting and the tab change animation.
        Thread.Sleep(1500);
        File.WriteAllBytes(Path.Combine(Folder, Prefix + name + ".png"), App.GetScreenshot().AsByteArray);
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
    /// Also runs the other adb commands the screenshots need.
    /// </summary>
    private static class StatusBar
    {
        public static void Enter()
        {
            // On iOS the workflow sets the simulator's status bar with simctl.
            if (AppFixture.IsIOS) return;

            Adb("shell", "settings", "put", "global", "sysui_demo_allowed", "1");
            Demo("enter");
            Demo("clock", "-e", "hhmm", "0941");
            Demo("battery", "-e", "level", "100", "-e", "plugged", "false");
            Demo("network", "-e", "wifi", "show", "-e", "level", "4");
            Demo("network", "-e", "mobile", "show", "-e", "datatype", "none", "-e", "level", "4");
            Demo("notifications", "-e", "visible", "false");
        }

        public static void Exit()
        {
            if (!AppFixture.IsIOS) Demo("exit");
        }

        private static void Demo(string command, params string[] extras) =>
            Adb(["shell", "am", "broadcast", "-a", "com.android.systemui.demo", "-e", "command", command, .. extras]);

        public static void Adb(params string[] args)
        {
            try
            {
                ProcessStartInfo info = new("adb") { RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (string arg in args) info.ArgumentList.Add(arg);
                using Process adb = Process.Start(info);
                string error = adb.StandardError.ReadToEnd();
                adb.WaitForExit(10_000);
                if (adb.ExitCode != 0) Console.WriteLine($"adb {string.Join(' ', args)} failed: {error}");
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            {
                Console.WriteLine($"Could not run adb: {ex.Message}");
            }
        }
    }
}
