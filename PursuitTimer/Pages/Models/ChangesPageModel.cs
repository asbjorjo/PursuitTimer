namespace PursuitTimer.Pages.Models;

public partial class ChangesPageModel : ObservableObject
{
    [ObservableProperty]
    public partial string Version { get; set; }

    [ObservableProperty]
    public partial string Heading { get; set; }

    [ObservableProperty]
    public partial List<ChangeItem> Changes { get; set; }

    public ChangesPageModel()
    {
        Version = AppInfo.VersionString;
        Heading = "Custom colours:";
        Changes = new List<ChangeItem>
        {
            new("Pick your own colours for splits above, within and below the target in Setup."),
            new("Saving Setup no longer restarts a running session. A new target applies straight away.")
        };
    }
}
