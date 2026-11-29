using System.Diagnostics;
using System.Text.RegularExpressions;
using OpenQA.Selenium.Appium.Enums;

[assembly: AssemblyFixture(typeof(PursuitTimer.UITests.AppFixture))]

namespace PursuitTimer.UITests;

/// <summary>
/// One Appium session for the whole run. Installs the APK named by
/// PURSUITTIMER_APK with its data cleared, on the device or emulator Appium sees.
/// Without an APK or a reachable Appium server the tests are skipped, unless
/// PURSUITTIMER_UITESTS_REQUIRED is set, in which case they fail.
/// </summary>
public sealed class AppFixture : IDisposable
{
    public AndroidDriver Driver { get; }

    public string SkipReason { get; }

    public AppFixture()
    {
        string apk = Environment.GetEnvironmentVariable("PURSUITTIMER_APK");
        string server = Environment.GetEnvironmentVariable("APPIUM_URL") ?? "http://127.0.0.1:4723";
        bool required = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PURSUITTIMER_UITESTS_REQUIRED"));

        try
        {
            if (string.IsNullOrEmpty(apk))
            {
                throw new InvalidOperationException("Set PURSUITTIMER_APK to the path of a debug APK built with EmbedAssembliesIntoApk=true.");
            }

            // dotnet test runs from the test output folder, so a relative path is
            // taken from the folder dotnet test was started in when it exists there.
            string apkPath = Path.IsPathRooted(apk) ? apk : Path.GetFullPath(apk, StartFolder());
            if (!File.Exists(apkPath))
            {
                throw new FileNotFoundException($"PURSUITTIMER_APK points at {apkPath}, which does not exist.");
            }

            AppiumOptions options = new()
            {
                AutomationName = AutomationName.AndroidUIAutomator2,
                PlatformName = "Android",
                App = apkPath,
            };
            // English strings, whatever the device language is.
            options.AddAdditionalAppiumOption("language", "en");
            options.AddAdditionalAppiumOption("locale", "US");
            options.AddAdditionalAppiumOption("autoGrantPermissions", true);
            options.AddAdditionalAppiumOption("newCommandTimeout", 300);

            Driver = new AndroidDriver(new Uri(server), options, TimeSpan.FromMinutes(5));
            Driver.Manage().Timeouts().ImplicitWait = TimeSpan.Zero;
        }
        catch (Exception ex) when (!required)
        {
            SkipReason = $"UI tests need an Appium server and an APK: {ex.Message}";
        }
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

    protected AndroidDriver App { get; }

    protected AppTest(AppFixture fixture)
    {
        Assert.SkipWhen(fixture.Driver == null, fixture.SkipReason ?? "");
        App = fixture.Driver;

        if (!_popupHandled)
        {
            // The "what's new" popup shows on the first launch of a version.
            if (WaitFor(() => Exists("ChangesPopup"), TimeSpan.FromSeconds(5)))
            {
                App.Navigate().Back();
                WaitFor(() => !Exists("ChangesPopup"), Timeout);
            }
            _popupHandled = true;
        }
    }

    protected AppiumElement Find(string automationId)
    {
        AppiumElement element = null;
        bool found = WaitFor(() => (element = App.FindElements(MobileBy.Id(automationId)).FirstOrDefault()) != null, Timeout);
        Assert.True(found, $"No element with AutomationId {automationId}");
        return element;
    }

    protected IReadOnlyList<AppiumElement> FindAll(string automationId) =>
        App.FindElements(MobileBy.Id(automationId));

    protected bool Exists(string automationId) => FindAll(automationId).Count > 0;

    protected AppiumElement FindText(string text)
    {
        AppiumElement element = null;
        bool found = WaitFor(() => (element = TryFindText(text)) != null, Timeout);
        Assert.True(found, $"No element showing {text}");
        return element;
    }

    private AppiumElement TryFindText(string text)
    {
        string quoted = text.Replace("\"", "\\\"");
        return App.FindElements(MobileBy.AndroidUIAutomator($"new UiSelector().description(\"{quoted}\")")).FirstOrDefault()
            ?? App.FindElements(MobileBy.AndroidUIAutomator($"new UiSelector().text(\"{quoted}\")")).FirstOrDefault();
    }

    /// <summary>
    /// Taps a bottom tab by its title.
    /// </summary>
    protected void Tab(string title) => FindText(title).Click();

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
            else App.Navigate().Back();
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
            if (App.IsKeyboardShown()) App.HideKeyboard();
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
