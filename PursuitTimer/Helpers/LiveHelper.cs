using System.IO;
using System.Net.Http;
using System.Threading;
using Microsoft.Maui.Authentication;
using PursuitTimer.Live;

namespace PursuitTimer.Helpers;

/// <summary>
/// Live timing from VeloTime: the signed-in account, the live settings and the live feed.
/// The logic lives in PursuitTimer.Core/Live.
/// </summary>
public static class LiveHelper
{
    // VeloTime's development environment, from its app developer guide. Production URLs come in milestone 3.
    private static readonly Uri Issuer = new("https://auth.development.veloti.me/realms/velotime");
    private static readonly Uri StatisticsApi = new("https://api.development.veloti.me/api/statistics/");
    private static readonly Uri FacilitiesApi = new("https://api.development.veloti.me/api/facilities/");
    private const string ClientId = "velotime-apps";

    /// <summary>Registered on the velotime-apps client; the platform projects route it back to the app.</summary>
    public const string CallbackScheme = "me.veloti.pursuittimer";
    private static readonly Uri RedirectUri = new($"{CallbackScheme}://auth");

#if DEBUG
    /// <summary>
    /// With this file in the app's data folder, a Debug build replays a recorded live session
    /// instead of calling VeloTime, signed in as a test rider. The UI tests use it.
    /// </summary>
    public const string ReplayFile = "live-replay.json";

    /// <summary>
    /// With this file in the app's data folder, a Debug build sells subscriptions from a fake store
    /// that charges nothing: <c>{ "tier": "None|Rider|Coach", "restorable": "None|Rider|Coach" }</c>.
    /// Without it, live timing stays locked, as in a build without a store key. The UI tests use it.
    /// </summary>
    public const string StoreFile = "live-store.json";
#endif

    private static readonly Lazy<ILiveStore> _store = new(CreateStore);

    private static readonly Lazy<(VeloTimeAccount Account, LiveFeedClient Client, LiveTiming Timing, CoursePointNames Points)> _live = new(Create);

    /// <summary>Where live timing subscriptions are bought, and what the user has.</summary>
    public static ILiveStore Store => _store.Value;

    /// <summary>The settings may run now: live off, or the subscription they need is there.</summary>
    public static bool Allows(LiveSettings settings) => LiveGate.Allows(Store, settings);

    /// <summary>The store's own page for managing subscriptions.</summary>
    public static Uri ManageSubscriptionsUrl =>
#if ANDROID
        new($"https://play.google.com/store/account/subscriptions?package={AppInfo.Current.PackageName}");
#else
        new("https://apps.apple.com/account/subscriptions");
#endif

    private static ILiveStore CreateStore()
    {
#if DEBUG
        string file = FilePathHelper.GetFilePath(StoreFile);
        if (File.Exists(file))
        {
            try
            {
                using System.Text.Json.JsonDocument json = System.Text.Json.JsonDocument.Parse(File.ReadAllText(file));
                static LiveTier Read(System.Text.Json.JsonElement root, string name) =>
                    root.TryGetProperty(name, out System.Text.Json.JsonElement value) && Enum.TryParse(value.GetString(), true, out LiveTier tier)
                        ? tier
                        : LiveTier.None;
                return new FakeLiveStore(Read(json.RootElement, "tier")) { Restorable = Read(json.RootElement, "restorable") };
            }
            catch (System.Text.Json.JsonException e)
            {
                System.Diagnostics.Debug.WriteLine($"Fake store: {e.Message}");
            }
        }
#endif
        // A build without RevenueCat's key for its store sells nothing.
        Plugin.RevenueCat.IRevenueCatManager revenueCat = RevenueCat
            ?? IPlatformApplication.Current?.Services.GetService(typeof(Plugin.RevenueCat.IRevenueCatManager)) as Plugin.RevenueCat.IRevenueCatManager;
        if (string.IsNullOrEmpty(RevenueCatKey))
        {
            StoreProblem = "no RevenueCat key in this build";
            return new NoLiveStore();
        }
        if (revenueCat is null)
        {
            StoreProblem = "RevenueCat isn't set up";
            return new NoLiveStore();
        }
        try
        {
            return new RevenueCatLiveStore(revenueCat);
        }
        catch (Exception e)
        {
            StoreProblem = $"RevenueCat: {e.GetType().Name}: {e.Message}";
            return new NoLiveStore();
        }
    }

    /// <summary>RevenueCat, set up by MauiProgram in a build with its key.</summary>
    internal static Plugin.RevenueCat.IRevenueCatManager RevenueCat { get; set; }

    /// <summary>Why nothing can be bought, for the paywall, or null when the store works.</summary>
    public static string StoreProblem { get; private set; }

    /// <summary>
    /// RevenueCat's public SDK key for this build's store, from the RevenueCatKey build property
    /// (the REVENUECAT_GOOGLE_KEY or REVENUECAT_APPLE_KEY variable in the alpha workflow), or empty.
    /// A Debug build can take RevenueCat's Test Store key.
    /// </summary>
    public static string RevenueCatKey { get; } = typeof(LiveHelper).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>()
        .FirstOrDefault(x => x.Key == "RevenueCatKey")?.Value?.Trim() ?? string.Empty;

    internal static LiveSettingsStore SettingsStore { get; } = new(PreferencesStore.Default);

    public static VeloTimeAccount Account => _live.Value.Account;

    public static LiveFeedClient Client => _live.Value.Client;

    public static LiveTiming Timing => _live.Value.Timing;

    /// <summary>Facilities and their timing points, from VeloTime's public Facilities API.</summary>
    public static CoursePointNames Points => _live.Value.Points;

    public static LiveSettings GetSettings() => SettingsStore.Get();

    public static void SaveSettings(LiveSettings value) => SettingsStore.Save(value);

    /// <summary>The timing points of the chosen track, or the one last ridden with live timing, or null.</summary>
    public static LiveTrack GetTrack() => SettingsStore.GetTrack();

    public static void SaveTrack(LiveTrack track) => SettingsStore.SaveTrack(track);

    private static (VeloTimeAccount, LiveFeedClient, LiveTiming, CoursePointNames) Create()
    {
        HttpMessageHandler handler = new SocketsHttpHandler();
        ITokenStore tokens = new SecureTokenStore();

#if DEBUG
        string replay = FilePathHelper.GetFilePath(ReplayFile);
        if (File.Exists(replay))
        {
            handler = new LiveReplayHandler(File.ReadAllText(replay));
            tokens = LiveReplayHandler.Tokens;
        }
#endif

        // No timeout: a live stream stays open for hours.
        HttpClient http = new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
        HttpClient statistics = new(handler, disposeHandler: false) { BaseAddress = StatisticsApi, Timeout = Timeout.InfiniteTimeSpan };
        HttpClient facilities = new(handler, disposeHandler: false) { BaseAddress = FacilitiesApi, Timeout = TimeSpan.FromSeconds(20) };

        VeloTimeAccount account = new(new VeloTimeSignIn(new VeloTimeSignInOptions(Issuer, ClientId, RedirectUri), http), tokens);
        LiveFeedClient client = new(statistics, account);
        CoursePointNames points = new(facilities, account);
        LiveTiming timing = new(client, points, entitlements: Store);
        timing.TrackFound += (_, track) => SettingsStore.SaveTrack(track);

        // Purchases belong to the VeloTime rider, so they follow them to their other devices.
        account.SignedInChanged += (_, _) => _ = Store.SetUserAsync(account.Tokens?.RiderId, default);
        _ = Task.Run(async () =>
        {
            await account.LoadAsync();
            await Store.SetUserAsync(account.Tokens?.RiderId, default);
        });
        return (account, client, timing, points);
    }

    /// <summary>
    /// Signs in to VeloTime in the system browser. Returns false when the user closed the browser.
    /// </summary>
    /// <exception cref="SignInRefusedException">VeloTime refused the sign-in.</exception>
    public static async Task<bool> SignInAsync(CancellationToken cancellationToken = default)
    {
        AuthorizationRequest request = Account.SignIn.CreateAuthorizationRequest();

        WebAuthenticatorResult result;
        try
        {
            result = await WebAuthenticator.Default.AuthenticateAsync(new WebAuthenticatorOptions
            {
                Url = request.Url,
                CallbackUrl = RedirectUri,
            }, cancellationToken);
        }
        catch (TaskCanceledException)
        {
            return false;
        }

        VeloTimeTokens tokens = await Account.SignIn.CompleteAsync(request, result.Properties, cancellationToken);
        await Account.SetTokensAsync(tokens);
        return true;
    }

    /// <summary>Tokens in the platform's secure storage (Keychain, Keystore).</summary>
    private sealed class SecureTokenStore : ITokenStore
    {
        private const string Key = "velotime-tokens";

        public async Task<string> ReadAsync()
        {
            try
            {
                return await SecureStorage.Default.GetAsync(Key);
            }
            catch (Exception)
            {
                // Secure storage can fail after a backup restore; signing in again fixes it.
                SecureStorage.Default.Remove(Key);
                return null;
            }
        }

        public Task WriteAsync(string value) => SecureStorage.Default.SetAsync(Key, value);

        public void Clear() => SecureStorage.Default.Remove(Key);
    }
}
