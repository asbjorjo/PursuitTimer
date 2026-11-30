namespace PursuitTimer.UITests;

/// <summary>
/// Checks the timing page background against the default colors:
/// red above, lime within and yellow below the target.
/// </summary>
public class ColorTests(AppFixture fixture) : AppTest(fixture)
{
    private void Configure(string target, string under, string over, bool monochrome)
    {
        GoIdle();
        Tab("Settings");

        SetEntry("TargetEntry", target);
        SetEntry("ToleranceUnderEntry", under);
        SetEntry("ToleranceOverEntry", over);

        // The switch is on when split colours are shown, so on means not monochrome.
        AppiumElement splitColorsSwitch = Find("SplitColorsSwitch");
        if ((splitColorsSwitch.GetAttribute("checked") == "true") == monochrome) splitColorsSwitch.Click();

        if (!monochrome) Find("ResetColorsButton").Click();

        Find("SaveButton").Click();
        Find("TimingText");
    }

    private (byte R, byte G, byte B) BackgroundAfterOneSplit()
    {
        TakeSplits(1);
        // Give the page a moment to repaint before the screenshot.
        Thread.Sleep(500);
        return ColorOf(Find("TimingText"));
    }

    private static void AssertNear((byte R, byte G, byte B) expected, (byte R, byte G, byte B) actual)
    {
        bool near = Math.Abs(expected.R - actual.R) < 24
            && Math.Abs(expected.G - actual.G) < 24
            && Math.Abs(expected.B - actual.B) < 24;
        Assert.True(near, $"Expected about {expected}, got {actual}");
    }

    [Fact]
    public void FasterThanTargetWithoutUnderTolerance_IsWithin()
    {
        Configure(target: "60", under: "0", over: "0", monochrome: false);

        AssertNear((0, 255, 0), BackgroundAfterOneSplit());
    }

    [Fact]
    public void SlowerThanTarget_IsAbove()
    {
        Configure(target: "0.01", under: "0", over: "0", monochrome: false);

        AssertNear((255, 0, 0), BackgroundAfterOneSplit());
    }

    [Fact]
    public void FasterThanUnderTolerance_IsBelow()
    {
        Configure(target: "60", under: "1", over: "0", monochrome: false);

        AssertNear((255, 255, 0), BackgroundAfterOneSplit());
    }

    [Fact]
    public void Monochrome_ShowsNoSplitColor()
    {
        Configure(target: "0.01", under: "0", over: "0", monochrome: true);

        (byte R, byte G, byte B) color = BackgroundAfterOneSplit();

        // A plain theme background: grey, so red, green and blue are about equal.
        Assert.True(Math.Abs(color.R - color.G) < 24 && Math.Abs(color.G - color.B) < 24, $"Got {color}");

        Configure(target: "0", under: "0", over: "0", monochrome: false);
    }

    /// <summary>Picks blue for over target in the colour sheet. Blue is preset 6.</summary>
    private void PickBlueForOver()
    {
        Find("ColorChipOver").Click();
        Find("ColorSheet");
        Find("ColorSwatch6").Click();
        Find("ColorSheetDoneButton").Click();
        Assert.True(WaitFor(() => !Exists("ColorSheet"), Timeout), "The colour sheet stayed open");
    }

    [Fact]
    public void PickedColor_ShowsOnTheChipAndIsUsedForSplits()
    {
        Configure(target: "0.01", under: "0", over: "0", monochrome: false);

        Tab("Settings");
        AssertNear((255, 0, 0), ColorOf(Find("ColorChipOver")));
        PickBlueForOver();
        AssertNear((0, 0, 255), ColorOf(Find("ColorChipOver")));
        Find("SaveButton").Click();
        Find("TimingText");

        AssertNear((0, 0, 255), BackgroundAfterOneSplit());

        Configure(target: "0", under: "0", over: "0", monochrome: false);
    }

    [Fact]
    public void Cancel_DiscardsAPickedColor()
    {
        Configure(target: "0.01", under: "0", over: "0", monochrome: false);

        Tab("Settings");
        PickBlueForOver();
        Find("CancelButton").Click();
        Find("TimingText");

        Tab("Settings");
        AssertNear((255, 0, 0), ColorOf(Find("ColorChipOver")));
        Find("CancelButton").Click();
        Find("TimingText");

        AssertNear((255, 0, 0), BackgroundAfterOneSplit());

        Configure(target: "0", under: "0", over: "0", monochrome: false);
    }
}
