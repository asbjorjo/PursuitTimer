namespace PursuitTimer.Pages;

public partial class SettingsPage : ContentPage
{
    SettingsPageModel model => (SettingsPageModel)BindingContext;

	public SettingsPage()
	{
		InitializeComponent();
	}

    protected override void OnAppearing()
    {
        model.Appearing();
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        model.Disappearing();
    }

    // The track list may have failed to load (offline): try again when it is opened.
    private void OnTrackPickerFocused(object sender, FocusEventArgs e) => _ = model.LoadLiveFacilitiesAsync();
}