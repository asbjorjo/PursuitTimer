using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenQA.Selenium.Appium.Enums;

[assembly: AssemblyFixture(typeof(PursuitTimer.UITests.AppFixture))]

namespace PursuitTimer.UITests;

/// <summary>
/// One Appium session for the whole run. On Android it installs the APK named by
/// PURSUITTIMER_APK with its data cleared, on the device or emulator Appium sees.
/// With PURSUITTIMER_PLATFORM=ios it installs the simulator app named by
/// PURSUITTIMER_APP on the simulator PURSUITTIMER_IOS_UDID names; only the store
/// screenshots run there. Without an app or a reachable Appium server the tests are
/// skipped, unless PURSUITTIMER_UITESTS_REQUIRED is set, in which case they fail.
/// </summary>
public sealed class AppFixture : IDisposable
{
    /// <summary>
    /// The Android package name, which is also the iOS bundle id.
    /// </summary>
    public const string Package = "me.veloti.pursuittimer";

    /// <summary>
    /// The device locale for the run, from PURSUITTIMER_UITEST_LOCALE, en-US by default.
    /// The tests themselves expect English; the store screenshots run in each locale.
    /// </summary>
    public static string Locale { get; } =
        Environment.GetEnvironmentVariable("PURSUITTIMER_UITEST_LOCALE") is { Length: > 0 } locale ? locale : "en-US";

    public static bool IsIOS { get; } =
        string.Equals(Environment.GetEnvironmentVariable("PURSUITTIMER_PLATFORM"), "ios", StringComparison.OrdinalIgnoreCase);

    public AppiumDriver Driver { get; }

    public string SkipReason { get; }

    public AppFixture()
    {
        string server = Environment.GetEnvironmentVariable("APPIUM_URL") ?? "http://127.0.0.1:4723";
        bool required = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PURSUITTIMER_UITESTS_REQUIRED"));

        try
        {
            Driver = IsIOS ? StartIOS(new Uri(server)) : StartAndroid(new Uri(server));
            Driver.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
        }
        catch (Exception ex) when (!required)
        {
            SkipReason = $"UI tests need an Appium server and an app: {ex.Message}";
        }
    }

    private static AndroidDriver StartAndroid(Uri server)
    {
        string apkPath = AppPath("PURSUITTIMER_APK", "a debug APK built with EmbedAssembliesIntoApk=true");

        AppiumOptions options = new()
        {
            AutomationName = AutomationName.AndroidUIAutomator2,
            PlatformName = "Android",
            App = apkPath,
        };
        // English strings, whatever the device language is, unless
        // PURSUITTIMER_UITEST_LOCALE names another, such as nb-NO.
        options.AddAdditionalAppiumOption("language", Locale.Split('-')[0]);
        options.AddAdditionalAppiumOption("locale", Locale.Split('-')[^1]);
        options.AddAdditionalAppiumOption("autoGrantPermissions", true);
        options.AddAdditionalAppiumOption("newCommandTimeout", 300);

        return new AndroidDriver(server, options, TimeSpan.FromMinutes(5));
    }

    /// <summary>
    /// Launch arguments that set the app's language and region on iOS, such as nb and nb_NO.
    /// </summary>
    public static string[] IOSLaunchArguments { get; } =
        ["-AppleLanguages", $"({Locale.Split('-')[0]})", "-AppleLocale", Locale.Replace('-', '_')];

    private static IOSDriver StartIOS(Uri server)
    {
        string appPath = AppPath("PURSUITTIMER_APP", "a Debug .app built for the iOS simulator");
        string udid = Environment.GetEnvironmentVariable("PURSUITTIMER_IOS_UDID");
        if (string.IsNullOrEmpty(udid)) throw new InvalidOperationException("Set PURSUITTIMER_IOS_UDID to the simulator to run on.");

        AppiumOptions options = new()
        {
            AutomationName = AutomationName.iOSXcuiTest,
            PlatformName = "iOS",
            App = appPath,
        };
        options.AddAdditionalAppiumOption("udid", udid);
        // The language goes to the app as launch arguments rather than to the whole
        // simulator, which Appium would restart for it.
        options.AddAdditionalAppiumOption("processArguments", new Dictionary<string, object> { ["args"] = IOSLaunchArguments });
        options.AddAdditionalAppiumOption("newCommandTimeout", 300);
        // The first session builds WebDriverAgent, which takes a few minutes.
        options.AddAdditionalAppiumOption("wdaLaunchTimeout", 600_000);
        options.AddAdditionalAppiumOption("wdaConnectionTimeout", 600_000);

        return new IOSDriver(server, options, TimeSpan.FromMinutes(15));
    }

    /// <summary>
    /// The full path of the app an environment variable names. dotnet test runs from
    /// the test output folder, so a relative path is taken from the folder dotnet
    /// test was started in when it exists there.
    /// </summary>
    private static string AppPath(string variable, string what)
    {
        string value = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(value)) throw new InvalidOperationException($"Set {variable} to the path of {what}.");

        string path = Path.IsPathRooted(value) ? value : Path.GetFullPath(value, StartFolder());
        if (!File.Exists(path) && !Directory.Exists(path))
        {
            throw new FileNotFoundException($"{variable} points at {path}, which does not exist.");
        }
        return path;
    }

    /// <summary>
    /// The repository root when the tests run from inside it, else the current folder.
    /// </summary>
    private static string StartFolder()
    {
        for (DirectoryInfo dir = new(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            if (File.Exists(Path.Combine(dir.FullName, "PursuitTimer.sln"))) return dir.FullName;
        }

        return Directory.GetCurrentDirectory();
    }

    public void Dispose()
    {
        Driver?.Quit();
    }
}

/// <summary>
/// Base for UI tests: finding elements, moving between tabs and reading colors.
/// </summary>
public abstract partial class AppTest
{
    protected static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    private static bool _popupHandled;

    protected AppiumDriver App { get; }

    /// <summary>
    /// The driver as an Android driver, for the tests that only run on Android.
    /// </summary>
    protected AndroidDriver Android => (AndroidDriver)App;

    protected static bool IsIOS => AppFixture.IsIOS;

    /// <summary>
    /// Only the store screenshots run on iOS; the tests are written for Android.
    /// </summary>
    protected virtual bool RunsOnIOS => false;

    protected AppTest(AppFixture fixture)
    {
        Assert.SkipWhen(IsIOS && !RunsOnIOS, "Runs on Android only.");
        Assert.SkipWhen(fixture.Driver == null, fixture.SkipReason ?? "");
        App = fixture.Driver;

        DismissSystemDialog();

        if (!_popupHandled)
        {
            // The "what's new" popup shows on the first launch of a version.
            if (WaitFor(() => Exists("ChangesPopup"), TimeSpan.FromSeconds(5)))
            {
                if (IsIOS)
                {
                    // It closes on a tap outside it, and iOS has no back button.
                    System.Drawing.Size size = App.Manage().Window.Size;
                    TapAt(size.Width / 2, size.Height / 12);
                }
                else
                {
                    App.Navigate().Back();
                }
                WaitFor(() => !Exists("ChangesPopup"), Timeout);
            }
            _popupHandled = true;
        }
    }

    protected AppiumElement Find(string automationId)
    {
        AppiumElement element = null;
        bool found = WaitFor(() =>
        {
            element = FindAll(automationId).FirstOrDefault();
            if (element == null) DismissSystemDialog();
            return element != null;
        }, Timeout);
        if (!found) Fail($"No element with AutomationId {automationId}");
        return element;
    }

    /// <summary>
    /// Elements by AutomationId. MAUI reports it as the resource id on Android; the
    /// content description and a bare resource id are tried too.
    /// </summary>
    protected IReadOnlyList<AppiumElement> FindAll(string automationId)
    {
        // On iOS MAUI sets the AutomationId as the accessibility identifier.
        if (IsIOS) return App.FindElements(MobileBy.AccessibilityId(automationId));

        IReadOnlyList<AppiumElement> elements = App.FindElements(MobileBy.Id(automationId));
        if (elements.Count == 0) elements = App.FindElements(MobileBy.AccessibilityId(automationId));
        if (elements.Count == 0)
        {
            elements = App.FindElements(MobileBy.AndroidUIAutomator($"new UiSelector().resourceIdMatches(\"(.*:id/)?{automationId}\")"));
        }
        return elements;
    }

    protected bool Exists(string automationId) => FindAll(automationId).Count > 0;

    /// <summary>
    /// Emulators on CI sometimes show "... isn't responding" for the launcher or
    /// system UI, covering the app. Picks Wait so the app is visible again.
    /// Returns true when a dialog was dismissed.
    /// </summary>
    protected bool DismissSystemDialog()
    {
        if (IsIOS) return false;

        AppiumElement wait = App.FindElements(MobileBy.Id("android:id/aerr_wait")).FirstOrDefault();
        if (wait == null) return false;

        wait.Click();
        if (Android.CurrentPackage != AppFixture.Package) App.ActivateApp(AppFixture.Package);
        return true;
    }

    /// <summary>
    /// Fails the test with what is on screen: the page source goes into the message,
    /// and the source and a screenshot are saved next to the test results.
    /// </summary>
    protected void Fail(string message)
    {
        string source = "";
        try
        {
            source = App.PageSource;
            string folder = Environment.GetEnvironmentVariable("PURSUITTIMER_UITEST_ARTIFACTS");
            if (!string.IsNullOrEmpty(folder))
            {
                Directory.CreateDirectory(folder);
                string name = $"{GetType().Name}-{DateTime.UtcNow:HHmmssfff}";
                File.WriteAllText(Path.Combine(folder, name + ".xml"), source);
                File.WriteAllBytes(Path.Combine(folder, name + ".png"), App.GetScreenshot().AsByteArray);
            }
        }
        catch (WebDriverException ex)
        {
            source = $"(could not read the screen: {ex.Message})";
        }

        string activity = "";
        if (!IsIOS)
        {
            try { activity = $" Package {Android.CurrentPackage}, activity {Android.CurrentActivity}."; } catch (WebDriverException) { }
        }

        Assert.Fail($"{message}.{activity} Screen:\n{Describe(source)}");
    }

    /// <summary>
    /// One line per element that has an id, text or description, so a failure
    /// message shows what is on screen without the whole layout tree.
    /// </summary>
    private static string Describe(string source)
    {
        try
        {
            IEnumerable<string> lines = System.Xml.Linq.XDocument.Parse(source).Descendants()
                .Select(e => new
                {
                    // Android's attribute names first, then iOS's.
                    Class = (string)e.Attribute("class") ?? (string)e.Attribute("type"),
                    Id = (string)e.Attribute("resource-id") ?? (string)e.Attribute("name"),
                    Text = (string)e.Attribute("text") ?? (string)e.Attribute("label") ?? (string)e.Attribute("value"),
                    Desc = (string)e.Attribute("content-desc"),
                    Bounds = (string)e.Attribute("bounds"),
                })
                .Where(x => !string.IsNullOrEmpty(x.Id) || !string.IsNullOrEmpty(x.Text) || !string.IsNullOrEmpty(x.Desc))
                .Select(x => $"  {x.Class?.Split('.').Last()} id={x.Id} text={x.Text} desc={x.Desc} {x.Bounds}")
                .Take(200);
            return string.Join("\n", lines);
        }
        catch (System.Xml.XmlException)
        {
            return source.Length > 6000 ? source[..6000] + "..." : source;
        }
    }

    protected AppiumElement FindText(string text)
    {
        AppiumElement element = null;
        bool found = WaitFor(() =>
        {
            element = TryFindText(text);
            if (element == null) DismissSystemDialog();
            return element != null;
        }, Timeout);
        if (!found) Fail($"No element showing {text}");
        return element;
    }

    private AppiumElement TryFindText(string text)
    {
        string quoted = text.Replace("\"", "\\\"");
        if (IsIOS)
        {
            return App.FindElements(MobileBy.IosNSPredicate($"label == \"{quoted}\" OR name == \"{quoted}\"")).FirstOrDefault();
        }

        return App.FindElements(MobileBy.AndroidUIAutomator($"new UiSelector().description(\"{quoted}\")")).FirstOrDefault()
            ?? App.FindElements(MobileBy.AndroidUIAutomator($"new UiSelector().text(\"{quoted}\")")).FirstOrDefault()
            // Buttons may show their text in capitals.
            ?? App.FindElements(MobileBy.AndroidUIAutomator($"new UiSelector().textMatches(\"(?i){quoted}\")")).FirstOrDefault();
    }

    /// <summary>
    /// Taps a bottom tab by its title.
    /// </summary>
    protected void Tab(string title) => FindText(title).Click();

    /// <summary>
    /// A finger tap held for a moment, as a person taps. The history rows sit in a
    /// SwipeView, which ignores the instant tap that a plain click sends.
    /// </summary>
    protected void Tap(AppiumElement element)
    {
        (int x, int y) = Center(element);
        TapAt(x, y);
    }

    protected void TapAt(int x, int y)
    {
        PointerInputDevice finger = new(PointerKind.Touch, "finger");
        ActionSequence tap = new(finger, 0);
        tap.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, x, y, TimeSpan.Zero));
        tap.AddAction(finger.CreatePointerDown(MouseButton.Touch));
        tap.AddAction(finger.CreatePause(TimeSpan.FromMilliseconds(120)));
        tap.AddAction(finger.CreatePointerUp(MouseButton.Touch));
        App.PerformActions([tap]);
    }

    /// <summary>
    /// Drags a finger across an element from right to left in small steps,
    /// at the height of <paramref name="at"/> when given.
    /// </summary>
    protected void SwipeLeft(AppiumElement element, AppiumElement at = null)
    {
        (int _, int y) = Center(at ?? element);
        int startX = element.Location.X + element.Size.Width * 9 / 10;
        int endX = element.Location.X + element.Size.Width / 20;
        const int steps = 20;

        PointerInputDevice finger = new(PointerKind.Touch, "finger");
        ActionSequence swipe = new(finger, 0);
        swipe.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, startX, y, TimeSpan.Zero));
        swipe.AddAction(finger.CreatePointerDown(MouseButton.Touch));
        swipe.AddAction(finger.CreatePause(TimeSpan.FromMilliseconds(100)));
        for (int i = 1; i <= steps; i++)
        {
            int x = startX + (endX - startX) * i / steps;
            swipe.AddAction(finger.CreatePointerMove(CoordinateOrigin.Viewport, x, y, TimeSpan.FromMilliseconds(40)));
        }
        // Hold still before letting go, so the release is not read as a fling.
        swipe.AddAction(finger.CreatePause(TimeSpan.FromMilliseconds(300)));
        swipe.AddAction(finger.CreatePointerUp(MouseButton.Touch));
        App.PerformActions([swipe]);
    }

    private static (int X, int Y) Center(AppiumElement element) =>
        (element.Location.X + element.Size.Width / 2, element.Location.Y + element.Size.Height / 2);

    protected string TimingText => Find("TimingText").Text;

    protected void TapTiming() => Find("TimingArea").Click();

    /// <summary>
    /// Shows the timing page with no session running. A running session is
    /// reset, which moves it into history.
    /// </summary>
    protected void GoIdle()
    {
        if (!Exists("TimingText"))
        {
            if (TryFindText("Timing") is AppiumElement timing) timing.Click();
            else App.ActivateApp(AppFixture.Package);
        }

        if (TimingText != "Start")
        {
            // Tapping the selected Timing tab, titled Reset while running, resets.
            Tab("Reset");
            Assert.True(WaitFor(() => TimingText == "Start", Timeout), "Session did not reset");
        }
    }

    /// <summary>
    /// Starts a session and takes the given number of splits.
    /// </summary>
    protected void TakeSplits(int count)
    {
        GoIdle();
        TapTiming();
        Assert.True(WaitFor(() => TimingText == "Split", Timeout));

        for (int i = 0; i < count; i++)
        {
            TapTiming();
        }

        Assert.True(WaitFor(() => SplitText().IsMatch(TimingText), Timeout), $"Unexpected timing text {TimingText}");
    }

    /// <summary>
    /// The color a little inside the top left corner of an element, from a screenshot.
    /// </summary>
    protected (byte R, byte G, byte B) ColorOf(AppiumElement element)
    {
        Png screen = Png.Read(App.GetScreenshot().AsByteArray);
        return screen.Pixel(element.Location.X + 20, element.Location.Y + 20);
    }

    protected void SetEntry(string automationId, string text)
    {
        AppiumElement entry = Find(automationId);
        entry.Click();
        entry.Clear();
        entry.SendKeys(text);
        HideKeyboard();
    }

    protected void HideKeyboard()
    {
        try
        {
            if (IsIOS)
            {
                // The number keyboard has no key that closes it. The settings page
                // hides it on a tap outside the fields.
                if (((IOSDriver)App).IsKeyboardShown() && FindAll("WithinRangeText").FirstOrDefault() is AppiumElement outside)
                {
                    Tap(outside);
                }
                return;
            }

            if (Android.IsKeyboardShown()) Android.HideKeyboard();
        }
        catch (WebDriverException)
        {
            // No keyboard to hide.
        }
    }

    protected static bool WaitFor(Func<bool> condition, TimeSpan timeout)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                if (condition()) return true;
            }
            catch (StaleElementReferenceException)
            {
            }

            if (watch.Elapsed > timeout) return false;
            Thread.Sleep(250);
        }
    }

    [GeneratedRegex(@"^\d{2}\.\d{2}$")]
    protected static partial Regex SplitText();
}
