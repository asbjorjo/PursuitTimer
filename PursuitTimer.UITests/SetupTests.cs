namespace PursuitTimer.UITests;

public class SetupTests(AppFixture fixture) : AppTest(fixture)
{
    [Fact]
    public void Save_KeepsTargetAndTolerances()
    {
        GoIdle();
        Tab("Settings");

        SetEntry("TargetEntry", "12.5");
        SetEntry("ToleranceUnderEntry", "0.25");
        SetEntry("ToleranceOverEntry", "0.5");
        Find("SaveButton").Click();

        // Save goes back to the timing page.
        Find("TimingText");

        Tab("Settings");
        Assert.Equal("12.50", Find("TargetEntry").Text);
        Assert.Equal("0.25", Find("ToleranceUnderEntry").Text);
        Assert.Equal("0.50", Find("ToleranceOverEntry").Text);
        Find("CancelButton").Click();
    }

    [Fact]
    public void Cancel_DiscardsChanges()
    {
        GoIdle();
        Tab("Settings");
        string before = Find("TargetEntry").Text;

        SetEntry("TargetEntry", "99");
        Find("CancelButton").Click();
        Find("TimingText");

        Tab("Settings");
        Assert.Equal(before, Find("TargetEntry").Text);
        Find("CancelButton").Click();
    }

    [Fact]
    public void ColorChip_OpensAndClosesTheColorSheet()
    {
        GoIdle();
        Tab("Settings");

        AppiumElement splitColorsSwitch = Find("SplitColorsSwitch");
        if (splitColorsSwitch.GetAttribute("checked") != "true") splitColorsSwitch.Click();

        Assert.False(Exists("ColorSheet"));
        Find("ColorChipOver").Click();
        Find("ColorSheet");
        Find("ColorSheetDoneButton").Click();
        Assert.True(WaitFor(() => !Exists("ColorSheet"), Timeout), "The colour sheet stayed open");

        Find("CancelButton").Click();
    }

    [Fact]
    public void WithinRange_FollowsTargetAndTolerances()
    {
        GoIdle();
        Tab("Settings");

        SetEntry("TargetEntry", "10");
        SetEntry("ToleranceUnderEntry", "0.2");
        SetEntry("ToleranceOverEntry", "0.3");

        Assert.True(
            WaitFor(() => Find("WithinRangeText").Text.Contains("9.80 – 10.30"), Timeout),
            $"Unexpected range text {Find("WithinRangeText").Text}");

        Find("CancelButton").Click();
    }

    [Fact]
    public void TurningSplitColoursOff_HidesTheColourChips()
    {
        GoIdle();
        Tab("Settings");

        AppiumElement splitColorsSwitch = Find("SplitColorsSwitch");
        if (splitColorsSwitch.GetAttribute("checked") != "true") splitColorsSwitch.Click();
        Find("ColorChipUnder");
        Find("ColorChipWithin");
        Find("ColorChipOver");

        splitColorsSwitch.Click();
        Assert.True(WaitFor(() => !Exists("ColorChipOver") && !Exists("ResetColorsButton"), Timeout),
            "The colour chips are still showing with split colours off");

        splitColorsSwitch.Click();
        Find("ColorChipOver");

        Find("CancelButton").Click();
    }
}
