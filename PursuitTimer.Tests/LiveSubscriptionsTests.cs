using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using PursuitTimer.Live;
using static PursuitTimer.Tests.LiveTestData;

namespace PursuitTimer.Tests;

public class LiveGateTests
{
    private static readonly LiveSettings Me = new(true, null, null, null, null);
    private static readonly LiveSettings Coached = new(true, OtherRider, "Kari", null, null);
    private static readonly LiveSettings Off = new(false, OtherRider, "Kari", null, null);

    [Fact]
    public void Needed_RiderForYourself_CoachForOthers_NothingWhenOff()
    {
        Assert.Equal(LiveTier.Rider, LiveGate.Needed(Me));
        Assert.Equal(LiveTier.Coach, LiveGate.Needed(Coached));
        Assert.Equal(LiveTier.None, LiveGate.Needed(Off));
    }

    [Fact]
    public void NoSubscription_AllowsOnlyLiveOff()
    {
        FakeLiveStore store = new();

        Assert.False(LiveGate.Allows(store, Me));
        Assert.False(LiveGate.Allows(store, Coached));
        Assert.True(LiveGate.Allows(store, Off));
    }

    [Fact]
    public void Rider_AllowsYourselfButNotCoachedRiders()
    {
        FakeLiveStore store = new(LiveTier.Rider);

        Assert.True(LiveGate.Allows(store, Me));
        Assert.False(LiveGate.Allows(store, Coached));
    }

    [Fact]
    public void Coach_AllowsBoth()
    {
        FakeLiveStore store = new(LiveTier.Coach);

        Assert.True(LiveGate.Allows(store, Me));
        Assert.True(LiveGate.Allows(store, Coached));
    }

    [Fact]
    public void Coach_IncludesRiderEvenWithoutTheRiderEntitlement()
    {
        Assert.Equal(LiveTier.Coach, LiveGate.Tier(new Entitlements(false, true)));
        Assert.True(LiveGate.Allows(new Entitlements(false, true), LiveTier.Rider));
        Assert.Equal(LiveTier.Rider, LiveGate.Tier(new Entitlements(true, false)));
    }

    [Fact]
    public void Expired_LocksAgain()
    {
        FakeLiveStore store = new(LiveTier.Coach);
        int changes = 0;
        store.Changed += (_, _) => changes++;

        store.Tier = LiveTier.None;

        Assert.False(LiveGate.Allows(store, Me));
        Assert.Equal(1, changes);
    }

    [Fact]
    public void NoStore_KeepsLiveLocked()
    {
        NoLiveStore store = new();

        Assert.False(store.IsAvailable);
        Assert.False(LiveGate.Allows(store, Me));
    }

    [Fact]
    public void Offer_CoachShowsOnlyCoach_RiderShowsBothCheapestFirst()
    {
        IReadOnlyList<LivePackage> packages = [.. FakeLiveStore.DefaultPackages.Reverse()];

        Assert.Equal(["rider_monthly", "rider_yearly", "coach_monthly", "coach_yearly"], LiveGate.Offer(packages, LiveTier.Rider).Select(x => x.Id));
        Assert.Equal(["coach_monthly", "coach_yearly"], LiveGate.Offer(packages, LiveTier.Coach).Select(x => x.Id));
    }

    private sealed class Entitlements(bool rider, bool coach) : IEntitlements
    {
        public bool HasLiveTiming => rider;
        public bool HasLiveCoach => coach;
        public event EventHandler Changed { add { } remove { } }
    }
}

public class FakeLiveStoreTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Purchase_UnlocksAndSaysSo()
    {
        FakeLiveStore store = new();
        int changes = 0;
        store.Changed += (_, _) => changes++;

        LivePurchaseResult result = await store.PurchaseAsync(store.Packages.First(x => x.Tier == LiveTier.Rider), Token);

        Assert.Equal(LivePurchaseResult.Purchased, result);
        Assert.True(store.HasLiveTiming);
        Assert.False(store.HasLiveCoach);
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task Upgrade_RiderToCoach()
    {
        FakeLiveStore store = new(LiveTier.Rider);

        await store.PurchaseAsync(store.Packages.First(x => x.Tier == LiveTier.Coach), Token);

        Assert.True(store.HasLiveCoach);
        Assert.True(store.HasLiveTiming);
    }

    [Fact]
    public async Task Cancelled_KeepsItLocked()
    {
        FakeLiveStore store = new() { NextPurchase = LivePurchaseResult.Cancelled };

        LivePurchaseResult result = await store.PurchaseAsync(store.Packages[0], Token);

        Assert.Equal(LivePurchaseResult.Cancelled, result);
        Assert.False(store.HasLiveTiming);
    }

    [Fact]
    public async Task Restore_GivesBackWhatWasBought()
    {
        FakeLiveStore store = new() { Restorable = LiveTier.Coach };

        Assert.True(await store.RestoreAsync(Token));
        Assert.True(store.HasLiveCoach);
    }

    [Fact]
    public async Task Restore_WithNothingBought_StaysLocked()
    {
        FakeLiveStore store = new();

        Assert.False(await store.RestoreAsync(Token));
    }
}

public class LiveStoreSetupTests
{
    [Theory]
    [InlineData("rider_monthly", LiveTier.Rider, LivePeriod.Monthly)]
    [InlineData("rider_yearly", LiveTier.Rider, LivePeriod.Yearly)]
    [InlineData("coach_monthly", LiveTier.Coach, LivePeriod.Monthly)]
    [InlineData("Coach_Annual", LiveTier.Coach, LivePeriod.Yearly)]
    [InlineData("$rc_monthly", LiveTier.None, LivePeriod.Monthly)]
    public void PackageIds_SayTierAndPeriod(string id, LiveTier tier, LivePeriod period)
    {
        Assert.Equal(tier, LiveStoreSetup.TierOf(id));
        Assert.Equal(period, LiveStoreSetup.PeriodOf(id));
    }

    [Fact]
    public void Period_FromTheStoreWhenTheIdDoesNotSay()
    {
        Assert.Equal(LivePeriod.Yearly, LiveStoreSetup.PeriodOf("coach", "YEAR"));
        Assert.Equal(LivePeriod.Monthly, LiveStoreSetup.PeriodOf("coach", "MONTH"));
    }

    [Theory]
    [InlineData(14, "DAY", 14)]
    [InlineData(2, "Week", 14)]
    [InlineData(1, "MONTH", 30)]
    [InlineData(1, "Unknown", 0)]
    [InlineData(3, null, 0)]
    public void TrialDays(int value, string unit, int days) => Assert.Equal(days, LiveStoreSetup.Days(value, unit));

    [Fact]
    public void Tier_FromActiveEntitlements()
    {
        Assert.Equal(LiveTier.None, LiveStoreSetup.TierFrom([]));
        Assert.Equal(LiveTier.None, LiveStoreSetup.TierFrom(null));
        Assert.Equal(LiveTier.Rider, LiveStoreSetup.TierFrom(["live_timing"]));
        Assert.Equal(LiveTier.Coach, LiveStoreSetup.TierFrom(["live_coach"]));
        Assert.Equal(LiveTier.Coach, LiveStoreSetup.TierFrom(["live_timing", "live_coach", "other"]));
    }
}

public class LiveTimingGateTests
{
    private static LiveTiming Live(QueueHandler api, IEntitlements entitlements)
    {
        QueueHandler facilities = new() { WhenEmpty = HttpStatusCode.NotFound };
        return new(
            new LiveFeedClient(new HttpClient(api) { BaseAddress = new Uri("https://api.example.test/api/statistics/") }, new FixedTokens()),
            new CoursePointNames(new HttpClient(facilities) { BaseAddress = new Uri("https://api.example.test/api/facilities/") }),
            new FakeTimeProvider(T0),
            entitlements);
    }

    [Fact]
    public async Task WithoutSubscription_DoesNotConnect()
    {
        QueueHandler api = new();

        LiveFeedStatus status = await Live(api, new FakeLiveStore()).RunAsync(
            new LiveSettings(true, null, null, null, null), () => new TimingTarget(), false, TestContext.Current.CancellationToken);

        Assert.Equal(LiveFeedStatus.SubscriptionNeeded, status);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task RiderSubscription_DoesNotFollowCoachedRiders()
    {
        QueueHandler api = new();

        LiveFeedStatus status = await Live(api, new FakeLiveStore(LiveTier.Rider)).RunAsync(
            new LiveSettings(true, OtherRider, "Kari", null, null), () => new TimingTarget(), false, TestContext.Current.CancellationToken);

        Assert.Equal(LiveFeedStatus.SubscriptionNeeded, status);
        Assert.Empty(api.Requests);
    }

    [Fact]
    public async Task SubscriptionEndingWhileRiding_StopsAtTheNextSession()
    {
        FakeLiveStore store = new(LiveTier.Rider);
        QueueHandler api = new();
        api.Then(Status(HttpStatusCode.NoContent))
            .Then(Stream([
                SessionEvent(Summary()),
                .. PursuitSamples(0, 9, 12, 17.5, 26.6).Select(SampleEvent),
                SessionEvent(Summary(NextSessionId)),
                SampleEvent(Sample(9, Green, Red, 100, 109, session: NextSessionId)),
            ]));
        LiveTiming live = Live(api, store);
        List<LiveTimingUpdate> updates = [];
        live.Updated += (_, update) =>
        {
            updates.Add(update);
            // The subscription ends mid-ride, after the first lap.
            if (update.Session.Splits.Count == 1) store.Tier = LiveTier.None;
        };
        using CancellationTokenSource cancel = new();

        LiveFeedStatus status = await live.RunAsync(new LiveSettings(true, null, null, null, null), () => new TimingTarget(), false, cancel.Token)
            .WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // The session being ridden kept updating to its end; the next one never showed.
        Assert.Equal(LiveFeedStatus.SubscriptionNeeded, status);
        Assert.Contains(updates, x => x.Intermediate?.CoursePointId == Red && x.Session.Splits.Count == 1);
        Assert.DoesNotContain(updates, x => x.NewSession);
        Assert.Equal(T0.UtcDateTime, updates.Last().Session.StartTime);
    }
}
