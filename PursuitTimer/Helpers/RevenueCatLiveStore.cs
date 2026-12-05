using System.Threading;
using Plugin.RevenueCat;
using Plugin.RevenueCat.Models;
using PursuitTimer.Live;

namespace PursuitTimer.Helpers;

/// <summary>
/// Live timing subscriptions sold through RevenueCat: the App Store on iOS and Mac, Google Play on
/// Android. Entitlements follow RevenueCat's customer info, which its SDK caches on the device, so
/// they hold offline for a while. Purchases belong to the VeloTime rider (their id is RevenueCat's
/// app user id).
/// </summary>
internal sealed class RevenueCatLiveStore : ILiveStore
{
    private readonly IRevenueCatManager _revenueCat;
    private readonly object _gate = new();
    private LiveTier _tier;
    private string _offering;

    public RevenueCatLiveStore(IRevenueCatManager revenueCat)
    {
        _revenueCat = revenueCat;
        _revenueCat.CustomerInfoUpdated += (_, e) => Update(e.CustomerInfoRequest);
    }

    public bool IsAvailable => true;

    public bool HasLiveTiming { get { lock (_gate) return _tier >= LiveTier.Rider; } }

    public bool HasLiveCoach { get { lock (_gate) return _tier == LiveTier.Coach; } }

    public event EventHandler Changed;

    public async Task RefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            Update(await _revenueCat.GetCustomerInfoAsync(false));
        }
        catch (Exception e)
        {
            // Offline: the last known entitlements stay.
            System.Diagnostics.Debug.WriteLine($"RevenueCat customer info: {e.Message}");
        }
    }

    public async Task<IReadOnlyList<LivePackage>> GetPackagesAsync(CancellationToken cancellationToken)
    {
        Offering offering = await _revenueCat.GetCurrentOfferingAsync();
        if (offering?.Packages is null) return [];

        lock (_gate) _offering = offering.Identifier;
        List<LivePackage> packages = [];
        foreach (Package package in offering.Packages)
        {
            LiveTier tier = LiveStoreSetup.TierOf(package.Identifier);
            StoreProduct product = package.StoreProduct;
            if (tier == LiveTier.None || product is null) continue;

            packages.Add(new LivePackage(
                package.Identifier,
                tier,
                product.PriceString ?? product.Price?.Formatted ?? string.Empty,
                LiveStoreSetup.PeriodOf(package.Identifier, product.SubscriptionPeriod?.Unit.ToString()),
                TrialDays(product)));
        }
        return packages;
    }

    /// <summary>The free trial: Play's free phase, or the App Store's free introductory offer.</summary>
    private static int TrialDays(StoreProduct product)
    {
        SubscriptionPeriod free = product.DefaultSubscriptionOption?.FreePhase?.BillingPeriod;
        if (free is not null) return LiveStoreSetup.Days(free.Value, free.Unit.ToString());

        StoreProductDiscount intro = product.IntroductoryDiscount;
        if (intro?.SubscriptionPeriod is not null
            && intro.PaymentMode?.Replace("_", string.Empty).Equals("freetrial", StringComparison.OrdinalIgnoreCase) == true)
        {
            return LiveStoreSetup.Days(intro.SubscriptionPeriod.Value, intro.SubscriptionPeriod.Unit.ToString()) * Math.Max(1, intro.NumberOfPeriods ?? 1);
        }
        return 0;
    }

    public async Task<LivePurchaseResult> PurchaseAsync(LivePackage package, CancellationToken cancellationToken)
    {
        string offering;
        lock (_gate) offering = _offering;
        if (offering is null) return LivePurchaseResult.Failed;

        object context = null;
#if ANDROID
        context = Platform.CurrentActivity;
#endif
        RevenueCatOperationResult<PurchaseResult> result =
            await _revenueCat.PurchaseWithOperationResultAsync(context, offering, package.Id);

        if (result.UserCancelled) return LivePurchaseResult.Cancelled;
        if (!result.IsSuccess)
        {
            System.Diagnostics.Debug.WriteLine($"RevenueCat purchase: {result.Error?.Code} {result.Error?.Message}");
            return LivePurchaseResult.Failed;
        }

        Update(result.Value?.CustomerInfo);
        return LivePurchaseResult.Purchased;
    }

    public async Task<bool> RestoreAsync(CancellationToken cancellationToken)
    {
        Update(await _revenueCat.RestoreAsync());
        return HasLiveTiming;
    }

    public async Task SetUserAsync(Guid? riderId, CancellationToken cancellationToken)
    {
        try
        {
            if (riderId is Guid id)
            {
                // Logging in again as the same user would only cost a request.
                string user = id.ToString();
                if (_revenueCat.AppUserId != user) Update(await _revenueCat.LoginAsync(user));
            }
            else if (!_revenueCat.IsAnonymous)
            {
                Update(await _revenueCat.LogOutAsync());
            }
        }
        catch (Exception e)
        {
            // Tried again at the next start or sign-in.
            System.Diagnostics.Debug.WriteLine($"RevenueCat user: {e.Message}");
        }
    }

    private void Update(CustomerInfo info)
    {
        if (info?.Subscriber?.Entitlements is null) return;

        DateTimeOffset now = DateTimeOffset.UtcNow;
        LiveTier tier = LiveStoreSetup.TierFrom(info.Subscriber.Entitlements
            .Where(x => x.Value is not null && (x.Value.IsActive ?? (x.Value.ExpiresDate is not { } expires || expires > now)))
            .Select(x => x.Key));

        lock (_gate)
        {
            if (_tier == tier) return;
            _tier = tier;
        }
        Changed?.Invoke(this, EventArgs.Empty);
    }
}
