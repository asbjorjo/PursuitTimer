using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

/// <summary>The subscription live timing needs: Rider for yourself, Coach (the higher tier) for riders you coach.</summary>
public enum LiveTier
{
    None,
    Rider,
    Coach,
}

/// <summary>What the signed-in user has paid for. Coach includes everything Rider gives.</summary>
public interface IEntitlements
{
    /// <summary>The <c>live_timing</c> entitlement: live timing for yourself.</summary>
    bool HasLiveTiming { get; }

    /// <summary>The <c>live_coach</c> entitlement: live timing for the riders you coach.</summary>
    bool HasLiveCoach { get; }

    /// <summary>An entitlement was gained or lost. Can be raised from a background thread.</summary>
    event EventHandler Changed;
}

/// <summary>A subscription offered on the paywall, with the store's localised price.</summary>
/// <param name="Id">The store's package id, passed back to buy it.</param>
/// <param name="Tier">What it unlocks.</param>
/// <param name="Price">Such as "kr 49,00", from the store.</param>
/// <param name="Period">How often it renews.</param>
/// <param name="TrialDays">Free days before the first payment, 0 for none.</param>
public sealed record LivePackage(string Id, LiveTier Tier, string Price, LivePeriod Period, int TrialDays);

public enum LivePeriod
{
    Monthly,
    Yearly,
}

public enum LivePurchaseResult
{
    /// <summary>Bought, or the store says it was already owned.</summary>
    Purchased,
    /// <summary>The user closed the store's sheet.</summary>
    Cancelled,
    /// <summary>The store refused or couldn't be reached.</summary>
    Failed,
}

/// <summary>
/// Where subscriptions are bought: RevenueCat in store builds, a fake one in Debug builds and tests,
/// and none in a build without a store key, which keeps live timing locked.
/// </summary>
public interface ILiveStore : IEntitlements
{
    /// <summary>False in a build without a store key: nothing can be bought, so live timing stays locked.</summary>
    bool IsAvailable { get; }

    /// <summary>Asks the store again; <see cref="IEntitlements.Changed"/> follows when anything changed.</summary>
    Task RefreshAsync(CancellationToken cancellationToken);

    /// <summary>The subscriptions on offer, empty when the store can't say now.</summary>
    Task<IReadOnlyList<LivePackage>> GetPackagesAsync(CancellationToken cancellationToken);

    Task<LivePurchaseResult> PurchaseAsync(LivePackage package, CancellationToken cancellationToken);

    /// <summary>Restores purchases made with the same store account. Returns true when live timing is unlocked after it.</summary>
    Task<bool> RestoreAsync(CancellationToken cancellationToken);

    /// <summary>
    /// Ties purchases to the signed-in VeloTime rider, so they follow the rider to other devices;
    /// null after signing out.
    /// </summary>
    Task SetUserAsync(Guid? riderId, CancellationToken cancellationToken);
}

/// <summary>
/// How RevenueCat is set up for PursuitTimer: the entitlement ids, and the default offering's
/// package ids, which say the tier (rider_ or coach_) and the period (_monthly or _yearly).
/// </summary>
public static class LiveStoreSetup
{
    public const string RiderEntitlement = "live_timing";
    public const string CoachEntitlement = "live_coach";

    /// <summary>The tier a package unlocks, from its id; None for a package this app doesn't sell.</summary>
    public static LiveTier TierOf(string packageId) =>
        packageId?.StartsWith("coach", StringComparison.OrdinalIgnoreCase) == true ? LiveTier.Coach
        : packageId?.StartsWith("rider", StringComparison.OrdinalIgnoreCase) == true ? LiveTier.Rider
        : LiveTier.None;

    /// <summary>Yearly for a package id or store period that says year or annual, otherwise monthly.</summary>
    public static LivePeriod PeriodOf(string packageId, string storePeriodUnit = null) =>
        Says(packageId, "year") || Says(packageId, "annual") || Says(storePeriodUnit, "year")
            ? LivePeriod.Yearly
            : LivePeriod.Monthly;

    /// <summary>Days in a store period such as 2 weeks or 1 month; 0 when the unit is unknown.</summary>
    public static int Days(int value, string unit) => value * (unit?.ToLowerInvariant() switch
    {
        "day" => 1,
        "week" => 7,
        "month" => 30,
        "year" => 365,
        _ => 0,
    });

    /// <summary>The tier the active entitlements give.</summary>
    public static LiveTier TierFrom(IEnumerable<string> activeEntitlements)
    {
        HashSet<string> active = [.. activeEntitlements ?? []];
        return active.Contains(CoachEntitlement) ? LiveTier.Coach
            : active.Contains(RiderEntitlement) ? LiveTier.Rider
            : LiveTier.None;
    }

    private static bool Says(string text, string word) => text?.Contains(word, StringComparison.OrdinalIgnoreCase) == true;
}

/// <summary>Which subscription each use of live timing needs.</summary>
public static class LiveGate
{
    /// <summary>Following yourself needs Rider; following a rider you coach needs Coach.</summary>
    public static LiveTier Needed(Guid? riderId) => riderId is null ? LiveTier.Rider : LiveTier.Coach;

    public static LiveTier Needed(LiveSettings settings) => settings.Enabled ? Needed(settings.RiderId) : LiveTier.None;

    /// <summary>The highest tier the user has.</summary>
    public static LiveTier Tier(IEntitlements entitlements) =>
        entitlements.HasLiveCoach ? LiveTier.Coach
        : entitlements.HasLiveTiming ? LiveTier.Rider
        : LiveTier.None;

    public static bool Allows(IEntitlements entitlements, LiveTier needed) => needed switch
    {
        LiveTier.None => true,
        LiveTier.Rider => Tier(entitlements) >= LiveTier.Rider,
        _ => Tier(entitlements) == LiveTier.Coach,
    };

    public static bool Allows(IEntitlements entitlements, LiveSettings settings) => Allows(entitlements, Needed(settings));

    /// <summary>The packages to offer for <paramref name="needed"/>: Coach only shows Coach, otherwise both.</summary>
    public static IReadOnlyList<LivePackage> Offer(IReadOnlyList<LivePackage> packages, LiveTier needed) =>
        [.. packages
            .Where(x => needed != LiveTier.Coach || x.Tier == LiveTier.Coach)
            .OrderBy(x => x.Tier)
            .ThenBy(x => x.Period)];
}

/// <summary>A build without a store key: nothing to buy, nothing unlocked.</summary>
public sealed class NoLiveStore : ILiveStore
{
    public bool IsAvailable => false;

    public bool HasLiveTiming => false;

    public bool HasLiveCoach => false;

    public event EventHandler Changed { add { } remove { } }

    public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<LivePackage>> GetPackagesAsync(CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<LivePackage>>([]);

    public Task<LivePurchaseResult> PurchaseAsync(LivePackage package, CancellationToken cancellationToken) =>
        Task.FromResult(LivePurchaseResult.Failed);

    public Task<bool> RestoreAsync(CancellationToken cancellationToken) => Task.FromResult(false);

    public Task SetUserAsync(Guid? riderId, CancellationToken cancellationToken) => Task.CompletedTask;
}

/// <summary>
/// A store that sells without charging, for Debug builds, UI tests and unit tests. Buying unlocks at
/// once; nothing is kept after the app closes.
/// </summary>
public sealed class FakeLiveStore : ILiveStore
{
    private readonly object _gate = new();
    private LiveTier _tier;

    public FakeLiveStore(LiveTier tier = LiveTier.None, IReadOnlyList<LivePackage> packages = null)
    {
        _tier = tier;
        Packages = packages ?? DefaultPackages;
    }

    /// <summary>Rider and Coach, monthly and yearly, with the 14-day trial.</summary>
    public static IReadOnlyList<LivePackage> DefaultPackages { get; } =
    [
        new("rider_monthly", LiveTier.Rider, "kr 49,00", LivePeriod.Monthly, 14),
        new("rider_yearly", LiveTier.Rider, "kr 490,00", LivePeriod.Yearly, 14),
        new("coach_monthly", LiveTier.Coach, "kr 99,00", LivePeriod.Monthly, 14),
        new("coach_yearly", LiveTier.Coach, "kr 990,00", LivePeriod.Yearly, 14),
    ];

    public IReadOnlyList<LivePackage> Packages { get; }

    /// <summary>The tier a restore gives back, as if bought earlier on another device.</summary>
    public LiveTier Restorable { get; set; }

    /// <summary>The next purchase returns this instead of buying, when set.</summary>
    public LivePurchaseResult? NextPurchase { get; set; }

    public bool IsAvailable => true;

    public LiveTier Tier
    {
        get { lock (_gate) return _tier; }
        set
        {
            lock (_gate)
            {
                if (_tier == value) return;
                _tier = value;
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }

    public bool HasLiveTiming => Tier >= LiveTier.Rider;

    public bool HasLiveCoach => Tier == LiveTier.Coach;

    public event EventHandler Changed;

    public Task RefreshAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<IReadOnlyList<LivePackage>> GetPackagesAsync(CancellationToken cancellationToken) => Task.FromResult(Packages);

    public Task<LivePurchaseResult> PurchaseAsync(LivePackage package, CancellationToken cancellationToken)
    {
        if (NextPurchase is LivePurchaseResult result)
        {
            NextPurchase = null;
            if (result != LivePurchaseResult.Purchased) return Task.FromResult(result);
        }
        if (package.Tier > Tier) Tier = package.Tier;
        return Task.FromResult(LivePurchaseResult.Purchased);
    }

    public Task<bool> RestoreAsync(CancellationToken cancellationToken)
    {
        if (Restorable > Tier) Tier = Restorable;
        return Task.FromResult(HasLiveTiming);
    }

    /// <summary>The rider purchases belong to, as the app last set it.</summary>
    public Guid? User { get; private set; }

    public Task SetUserAsync(Guid? riderId, CancellationToken cancellationToken)
    {
        User = riderId;
        return Task.CompletedTask;
    }
}
