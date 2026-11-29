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
        if (sender is BindableObject { BindingContext: SessionSummary session })
        {
            model.Delete(session);
        }
    }
}
