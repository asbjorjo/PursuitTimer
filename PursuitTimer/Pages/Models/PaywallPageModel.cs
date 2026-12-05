using System.Collections.ObjectModel;
using System.Threading;
using PursuitTimer.Helpers;
using PursuitTimer.Live;

namespace PursuitTimer.Pages.Models;

/// <summary>
/// Offers the live timing subscriptions: what Live does, the Rider and Coach packages with the
/// store's prices and trial, buying, restoring and the terms.
/// </summary>
public partial class PaywallPageModel : ObservableObject
{
    public const string TermsUrl = "https://www.apple.com/legal/internet-services/itunes/dev/stdeula/";
    public const string PrivacyUrl = "https://github.com/asbjorjo/PursuitTimer/blob/master/privacy.md";

    private readonly ILiveStore _store;
    private readonly TaskCompletionSource<bool> _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public PaywallPageModel(ILiveStore store, LiveTier needed)
    {
        _store = store;
        Needed = needed;
        Heading = needed == LiveTier.Coach ? AppResources.PaywallCoachHeading : AppResources.PaywallHeading;
        Pitch = needed == LiveTier.Coach ? AppResources.PaywallCoachPitch : AppResources.PaywallPitch;
    }

    public LiveTier Needed { get; }

    public string Heading { get; }

    public string Pitch { get; }

    /// <summary>The packages on offer; Coach only when following a coached rider.</summary>
    public ObservableCollection<PaywallOption> Packages { get; } = [];

    /// <summary>Why nothing can be bought, or how a purchase went, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    public partial string Message { get; set; } = string.Empty;

    public bool HasMessage => !string.IsNullOrEmpty(Message);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    [NotifyCanExecuteChangedFor(nameof(BuyCommand), nameof(RestoreCommand))]
    public partial bool IsBusy { get; set; }

    public bool IsIdle => !IsBusy;

    /// <summary>Completes when the page closes: true when what was needed is unlocked.</summary>
    public Task<bool> Closed => _closed.Task;

    public bool Unlocked => LiveGate.Allows(_store, Needed);

    public async Task LoadAsync()
    {
        if (!_store.IsAvailable)
        {
            // The reason helps tell a missing key from a setup problem in test builds.
            Message = LiveHelper.StoreProblem is { } problem
                ? $"{AppResources.PaywallUnavailable} ({problem})"
                : AppResources.PaywallUnavailable;
            return;
        }

        IsBusy = true;
        try
        {
            IReadOnlyList<LivePackage> packages = await _store.GetPackagesAsync(CancellationToken.None);
            Packages.Clear();
            foreach (LivePackage package in LiveGate.Offer(packages, Needed))
            {
                Packages.Add(new PaywallOption(package, BuyCommand));
            }
            Message = Packages.Count == 0 ? AppResources.PaywallNoPackages : string.Empty;
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Paywall packages: {e}");
            Message = AppResources.PaywallNoPackages;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanAct() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanAct))]
    public async Task Buy(PaywallOption option)
    {
        if (option is null) return;
        IsBusy = true;
        Message = string.Empty;
        try
        {
            LivePurchaseResult result = await _store.PurchaseAsync(option.Package, CancellationToken.None);
            if (result == LivePurchaseResult.Purchased && Unlocked)
            {
                await CloseAsync();
                return;
            }
            Message = result == LivePurchaseResult.Cancelled ? string.Empty : AppResources.PaywallPurchaseFailed;
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Paywall purchase: {e}");
            Message = AppResources.PaywallPurchaseFailed;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand(CanExecute = nameof(CanAct))]
    public async Task Restore()
    {
        IsBusy = true;
        Message = string.Empty;
        try
        {
            await _store.RestoreAsync(CancellationToken.None);
            if (Unlocked)
            {
                await CloseAsync();
                return;
            }
            Message = AppResources.PaywallNothingToRestore;
        }
        catch (Exception e)
        {
            System.Diagnostics.Debug.WriteLine($"Paywall restore: {e}");
            Message = AppResources.PaywallPurchaseFailed;
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    public Task Close() => CloseAsync();

    [RelayCommand]
    public Task OpenLink(string url) => Launcher.Default.OpenAsync(new Uri(url));

    private async Task CloseAsync()
    {
        if (_closed.Task.IsCompleted) return;
        INavigation navigation = Shell.Current?.Navigation;
        if (navigation is not null && navigation.ModalStack.Count > 0)
        {
            await navigation.PopModalAsync();
        }
        _closed.TrySetResult(Unlocked);
    }

    /// <summary>The page was closed another way, such as the back button.</summary>
    internal void Dismissed() => _closed.TrySetResult(Unlocked);
}

/// <summary>A package on the paywall, with its texts.</summary>
public sealed class PaywallOption
{
    public PaywallOption(LivePackage package, IAsyncRelayCommand<PaywallOption> buy)
    {
        Package = package;
        Buy = new Command(() =>
        {
            if (buy.CanExecute(this)) buy.Execute(this);
        });
        Name = string.Format(AppResources.PaywallPackageName,
            package.Tier == LiveTier.Coach ? AppResources.PaywallCoach : AppResources.PaywallRider,
            package.Period == LivePeriod.Yearly ? AppResources.PaywallYearly : AppResources.PaywallMonthly);
        Price = string.Format(
            package.Period == LivePeriod.Yearly ? AppResources.PaywallPerYear : AppResources.PaywallPerMonth, package.Price);
        Terms = package.TrialDays > 0
            ? string.Format(AppResources.PaywallTrial, package.TrialDays)
            : AppResources.PaywallRenews;
    }

    public LivePackage Package { get; }

    /// <summary>Buys this package with the page's buy command.</summary>
    public System.Windows.Input.ICommand Buy { get; }

    /// <summary>"Rider, monthly".</summary>
    public string Name { get; }

    /// <summary>"kr 49,00 per month".</summary>
    public string Price { get; }

    /// <summary>"14 days free, then it renews until cancelled", or the renewal note alone.</summary>
    public string Terms { get; }
}
