namespace PursuitTimer.Pages;

[QueryProperty(nameof(SessionId), "id")]
public partial class SummaryPage : ContentPage
{
    SummaryPageModel vm => (SummaryPageModel)BindingContext;

    private string _sessionId;

    /// <summary>
    /// Set when the page is opened from History. The Shell hides the nav bar app-wide,
    /// so it is shown here to give a pushed page a back button on iOS.
    /// </summary>
    public string SessionId
    {
        get => _sessionId;
        set
        {
            _sessionId = value;
            Shell.SetNavBarIsVisible(this, !string.IsNullOrEmpty(value));
        }
    }

    public SummaryPage()
	{
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        vm.Initialize(SessionId);
    }
}