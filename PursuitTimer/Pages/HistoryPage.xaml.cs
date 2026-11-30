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
        // Fall back to the row's binding context in case the swipe item has none.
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
