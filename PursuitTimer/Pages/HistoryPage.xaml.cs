namespace PursuitTimer.Pages;

public partial class HistoryPage : ContentPage
{
    HistoryPageModel model => (HistoryPageModel)BindingContext;

    public HistoryPage()
    {
        InitializeComponent();
    }

    protected override void OnAppearing()
    {
        model.Load();
    }

    private async void OnSessionTapped(object sender, TappedEventArgs e)
    {
        if (sender is BindableObject { BindingContext: SessionSummary session })
        {
            await model.Open(session);
        }
    }

    private void OnDeleteInvoked(object sender, EventArgs e)
    {
        System.Diagnostics.Debug.WriteLine("History delete: invoked");
        // A swipe item does not always get its row's binding context on Android,
        // so look up the tree for the session too.
        for (Element element = sender as Element; element is not null; element = element.Parent)
        {
            if (element.BindingContext is SessionSummary session)
            {
                model.Delete(session);
                return;
            }
        }
        System.Diagnostics.Debug.WriteLine($"History delete: no session found from {sender}");
    }
}
