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
}
