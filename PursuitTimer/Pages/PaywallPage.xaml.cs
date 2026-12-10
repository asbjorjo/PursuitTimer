using PursuitTimer.Helpers;
using PursuitTimer.Live;

namespace PursuitTimer.Pages;

/// <summary>The live timing subscriptions, shown over the current page.</summary>
public partial class PaywallPage : ContentPage
{
    private readonly PaywallPageModel _model;

    public PaywallPage(PaywallPageModel model)
    {
        _model = model;
        BindingContext = model;
        InitializeComponent();
    }

    /// <summary>
    /// Offers what <paramref name="needed"/> takes. Returns true when it is unlocked by the time the
    /// page closes.
    /// </summary>
    public static async Task<bool> ShowAsync(LiveTier needed)
    {
        PaywallPageModel model = new(LiveHelper.Store, needed);
        await Shell.Current.Navigation.PushModalAsync(new PaywallPage(model));
        _ = model.LoadAsync();
        return await model.Closed;
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        _model.Dismissed();
    }
}
