using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Messaging.Messages;
using PursuitTimer.Helpers;
using PursuitTimer.Live;

namespace PursuitTimer.Pages.Models;

public partial class SettingsPageModel : ObservableObject
{
    [ObservableProperty]
    public partial bool Monochrome { get; set; } = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DuplicateColorWarning), nameof(HasDuplicateColors), nameof(TextColorAbove))]
    public partial Color ColorAbove { get; set; } = TimingSettings.Default.Above;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DuplicateColorWarning), nameof(HasDuplicateColors), nameof(TextColorWithin))]
    public partial Color ColorWithin { get; set; } = TimingSettings.Default.Within;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DuplicateColorWarning), nameof(HasDuplicateColors), nameof(TextColorBelow))]
    public partial Color ColorBelow { get; set; } = TimingSettings.Default.Below;

    /// <summary>
    /// A short note when two or more states share a color, or empty when they all differ.
    /// Sharing is allowed; this only points it out.
    /// </summary>
    public string DuplicateColorWarning
    {
        get
        {
            return ColorHelper.FindClash(ColorAbove, ColorWithin, ColorBelow) switch
            {
                ColorClash.All => AppResources.ColorsSameAll,
                ColorClash.AboveWithin => AppResources.ColorsSameAboveWithin,
                ColorClash.AboveBelow => AppResources.ColorsSameAboveBelow,
                ColorClash.WithinBelow => AppResources.ColorsSameWithinBelow,
                _ => string.Empty,
            };
        }
    }

    public bool HasDuplicateColors => !string.IsNullOrEmpty(DuplicateColorWarning);

    /// <summary>Text on each colour chip, black or white to stay readable on the chip's colour.</summary>
    public Color TextColorAbove => ColorHelper.ReadableTextColor(ColorAbove);
    public Color TextColorWithin => ColorHelper.ReadableTextColor(ColorWithin);
    public Color TextColorBelow => ColorHelper.ReadableTextColor(ColorBelow);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WithinRangeText), nameof(SampleUnder), nameof(SampleWithin), nameof(SampleOver))]
    public partial double Target { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WithinRangeText), nameof(SampleUnder), nameof(SampleWithin), nameof(SampleOver))]
    public partial double ToleranceOver { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(WithinRangeText), nameof(SampleUnder), nameof(SampleWithin), nameof(SampleOver))]
    public partial double ToleranceUnder { get; set; }

    /// <summary>The range of times that count as within target, e.g. "Within target: 9.80 – 10.30 s".</summary>
    public string WithinRangeText
    {
        get
        {
            (double low, double high) = TargetPreviewHelper.WithinRange(Target, ToleranceUnder, ToleranceOver);
            return string.Format(AppResources.WithinRange, low, high);
        }
    }

    // One sample time per result, shown on the colour chips.
    public string SampleUnder => TargetPreviewHelper.Samples(Target, ToleranceUnder, ToleranceOver).Under.ToString("F2");
    public string SampleWithin => TargetPreviewHelper.Samples(Target, ToleranceUnder, ToleranceOver).Within.ToString("F2");
    public string SampleOver => TargetPreviewHelper.Samples(Target, ToleranceUnder, ToleranceOver).Over.ToString("F2");

    private enum ColorSlot { None, Above, Within, Below }

    private ColorSlot _editing = ColorSlot.None;

    /// <summary>True while the bottom sheet for picking one colour is open.</summary>
    [ObservableProperty]
    public partial bool IsColorSheetOpen { get; set; }

    [ObservableProperty]
    public partial string ColorSheetTitle { get; set; } = string.Empty;

    /// <summary>The colour shown in the sheet; changes go straight to the colour being edited.</summary>
    [ObservableProperty]
    public partial Color SheetColor { get; set; } = Colors.Transparent;

    partial void OnSheetColorChanged(Color value)
    {
        switch (_editing)
        {
            case ColorSlot.Above: ColorAbove = value; break;
            case ColorSlot.Within: ColorWithin = value; break;
            case ColorSlot.Below: ColorBelow = value; break;
        }
    }

    [RelayCommand]
    public void EditColor(string slot)
    {
        if (Monochrome || !Enum.TryParse(slot, out ColorSlot parsed) || parsed == ColorSlot.None) return;

        _editing = ColorSlot.None;
        (SheetColor, ColorSheetTitle) = parsed switch
        {
            ColorSlot.Above => (ColorAbove, AppResources.ColorAbove),
            ColorSlot.Within => (ColorWithin, AppResources.ColorWithin),
            _ => (ColorBelow, AppResources.ColorBelow),
        };
        _editing = parsed;
        IsColorSheetOpen = true;
    }

    [RelayCommand]
    public void CloseColorSheet()
    {
        _editing = ColorSlot.None;
        IsColorSheetOpen = false;
    }

    public List<RetentionOption> RetentionOptions { get; } =
    [
        new(0, AppResources.KeepForever),
        new(1, AppResources.KeepOneMonth),
        new(3, AppResources.KeepThreeMonths),
        new(6, AppResources.KeepSixMonths),
        new(12, AppResources.KeepOneYear),
    ];

    [ObservableProperty]
    public partial RetentionOption SelectedRetention { get; set; }

    /// <summary>Live timing from VeloTime is on.</summary>
    [ObservableProperty]
    public partial bool LiveEnabled { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSignedOut))]
    public partial bool IsSignedIn { get; set; }

    public bool IsSignedOut => !IsSignedIn;

    /// <summary>"Signed in as Kari Nordmann".</summary>
    [ObservableProperty]
    public partial string SignedInText { get; set; } = string.Empty;

    /// <summary>A sign-in problem to show, or empty.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLiveMessage))]
    public partial string LiveMessage { get; set; } = string.Empty;

    public bool HasLiveMessage => !string.IsNullOrEmpty(LiveMessage);

    /// <summary>Me, then the riders who invited the signed-in coach on VeloTime.</summary>
    public ObservableCollection<LiveRiderOption> LiveRiders { get; } = [];

    [ObservableProperty]
    public partial LiveRiderOption SelectedLiveRider { get; set; }

    /// <summary>The green line, then the points of the track last ridden with live timing.</summary>
    public ObservableCollection<LiveLapOption> LiveLapPoints { get; } = [];

    [ObservableProperty]
    public partial LiveLapOption SelectedLiveLap { get; set; }

    /// <summary>The track's points other than the lap point, each shown or hidden as an intermediate.</summary>
    public ObservableCollection<LiveIntermediateOption> LiveIntermediates { get; } = [];

    /// <summary>A live session has shown which timing points the track has.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNoLiveTrack))]
    public partial bool HasLiveTrack { get; set; }

    public bool HasNoLiveTrack => !HasLiveTrack;

    private LiveTrack _liveTrack;
    private readonly Dictionary<Guid, bool> _shownPoints = [];
    private bool _loadingFacilities;
    private bool _showingFacility;

    /// <summary>
    /// VeloTime's facilities, so the track can be chosen before riding. Replaced as a whole, so the
    /// picker shows every new list.
    /// </summary>
    [ObservableProperty]
    public partial IReadOnlyList<LiveFacilityOption> LiveFacilities { get; set; } = [];

    /// <summary>How the track list stands: loading, how many tracks, or why it failed.</summary>
    [ObservableProperty]
    public partial string LiveTracksStatus { get; set; } = string.Empty;

    [ObservableProperty]
    public partial LiveFacilityOption SelectedLiveFacility { get; set; }

    private void LoadLiveTrack(LiveSettings settings) => ShowTrack(LiveHelper.GetTrack(), settings);

    private DateTimeOffset _facilitiesLoadedAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Lists VeloTime's facilities, with the current track's facility chosen. Refreshed when Settings
    /// opens, at most once a minute; while the list is empty (offline), tried again when live timing
    /// is turned on, after signing in and when the track list is opened.
    /// </summary>
    internal async Task LoadLiveFacilitiesAsync(bool refresh = false)
    {
        if (_loadingFacilities) return;
        bool due = refresh && DateTimeOffset.UtcNow - _facilitiesLoadedAt >= TimeSpan.FromMinutes(1);
        if (LiveFacilities.Count > 0 && !due) return;

        _loadingFacilities = true;
        try
        {
            if (LiveFacilities.Count == 0) LiveTracksStatus = AppResources.LiveTracksLoading;
            IReadOnlyList<LiveFacility> facilities = await LiveHelper.Points.GetFacilitiesAsync(default);
            if (facilities.Count == 0)
            {
                LiveTracksStatus = AppResources.LiveTracksNone;
                return;
            }

            _facilitiesLoadedAt = DateTimeOffset.UtcNow;
            _showingFacility = true;
            LiveFacilities = [.. facilities.Select(x => new LiveFacilityOption(x.Id, x.Name))];
            SelectedLiveFacility = LiveFacilities.FirstOrDefault(x => x.Id == _liveTrack?.FacilityId);
            _showingFacility = false;
            LiveTracksStatus = string.Format(AppResources.LiveTracksFound, LiveFacilities.Count);
        }
        catch (Exception e)
        {
            // Every failure shows, with what went wrong, so it can be told apart on a device.
            System.Diagnostics.Debug.WriteLine($"VeloTime tracks: {e}");
            LiveTracksStatus = string.Format(AppResources.LiveTracksFailed,
                e is LiveFetchException ? e.Message : $"{e.GetType().Name}: {e.Message}");
        }
        finally
        {
            _showingFacility = false;
            _loadingFacilities = false;
        }
    }

    partial void OnLiveEnabledChanged(bool value)
    {
        if (value && !_gating && !LiveGate.Allows(LiveHelper.Store, LiveTier.Rider))
        {
            // Turned on without a subscription: the paywall first, and on only once bought.
            MainThread.BeginInvokeOnMainThread(async () =>
            {
                SetLiveEnabled(false);
                if (await OpenPaywallAsync(LiveTier.Rider)) SetLiveEnabled(true);
            });
            return;
        }
        if (value) _ = LoadLiveFacilitiesAsync();
    }

    private void SetLiveEnabled(bool value)
    {
        _gating = true;
        LiveEnabled = value;
        _gating = false;
        if (value) _ = LoadLiveFacilitiesAsync();
    }

    partial void OnSelectedLiveRiderChanged(LiveRiderOption value)
    {
        if (_gating || value?.Id is null || LiveGate.Allows(LiveHelper.Store, LiveTier.Coach)) return;

        // A coached rider needs Coach: the paywall first, and back to Me unless it was bought.
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            ShowRider(LiveRiders.FirstOrDefault());
            if (await OpenPaywallAsync(LiveTier.Coach)) ShowRider(value);
        });
    }

    /// <summary>Chooses a rider without asking for a subscription: the saved one, or after buying.</summary>
    private void ShowRider(LiveRiderOption rider)
    {
        _gating = true;
        SelectedLiveRider = rider;
        _gating = false;
    }

    /// <summary>Settings changed by the app, not the user: no paywall.</summary>
    private bool _gating;

    /// <summary>
    /// The paywall shown over Settings, until Settings shows again without it. Closing it shows
    /// Settings again, which must keep the choices made so far rather than reload the saved ones.
    /// </summary>
    private Task<bool> _paywall;

    private async Task<bool> OpenPaywallAsync(LiveTier needed)
    {
        if (_paywall is { IsCompleted: false }) return false;
        Task<bool> paywall = PaywallPage.ShowAsync(needed);
        _paywall = paywall;
        bool unlocked = await paywall;
        ShowSubscription();
        if (unlocked) LiveMessage = string.Empty;
        return unlocked;
    }

    /// <summary>"Rider", "Coach", "None" or not available in this build.</summary>
    [ObservableProperty]
    public partial string SubscriptionText { get; set; } = string.Empty;

    /// <summary>The store sells something the user doesn't have yet.</summary>
    [ObservableProperty]
    public partial bool CanSubscribe { get; set; }

    /// <summary>The user has a subscription to manage in the store.</summary>
    [ObservableProperty]
    public partial bool CanManageSubscription { get; set; }

    private void ShowSubscription()
    {
        ILiveStore store = LiveHelper.Store;
        LiveTier tier = LiveGate.Tier(store);
        SubscriptionText = !store.IsAvailable ? AppResources.SubscriptionUnavailable : tier switch
        {
            LiveTier.Coach => AppResources.PaywallCoach,
            LiveTier.Rider => AppResources.PaywallRider,
            _ => AppResources.SubscriptionNone,
        };
        CanSubscribe = store.IsAvailable && tier != LiveTier.Coach;
        CanManageSubscription = store.IsAvailable && tier != LiveTier.None;
    }

    private void OnEntitlementsChanged(object sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(ShowSubscription);

    public SettingsPageModel()
    {
        LiveHelper.Store.Changed += OnEntitlementsChanged;
    }

    /// <summary>Rider when there is none yet, otherwise the upgrade to Coach.</summary>
    [RelayCommand]
    public Task Subscribe() => OpenPaywallAsync(LiveGate.Tier(LiveHelper.Store) == LiveTier.None ? LiveTier.Rider : LiveTier.Coach);

    [RelayCommand]
    public Task ManageSubscription() => Launcher.Default.OpenAsync(LiveHelper.ManageSubscriptionsUrl);

    partial void OnSelectedLiveFacilityChanged(LiveFacilityOption value)
    {
        if (_showingFacility || value is null || value.Id == _liveTrack?.FacilityId) return;
        _ = ChooseFacilityAsync(value);
    }

    /// <summary>Reads the chosen facility's timing points, keeping the choices made for them before.</summary>
    private async Task ChooseFacilityAsync(LiveFacilityOption facility)
    {
        LiveTracksStatus = AppResources.LiveTracksLoading;
        LiveTrack track;
        try
        {
            track = await LiveHelper.Points.GetTrackAsync(facility.Id, default);
        }
        catch (Exception e)
        {
            track = null;
            LiveTracksStatus = string.Format(AppResources.LiveTrackFailed, $"{e.GetType().Name}: {e.Message}");
            return;
        }
        if (SelectedLiveFacility != facility) return;
        if (track is null)
        {
            LiveTracksStatus = string.Format(AppResources.LiveTrackFailed, LiveHelper.Points.LastTrackFailure);
            return;
        }

        LiveTracksStatus = track.Points.Count == 0
            ? AppResources.LiveTrackNoPoints
            : string.Format(AppResources.LiveTrackPoints, track.Points.Count);

        ShowTrack(track, _liveSettings with { LapPoint = SelectedLiveLap?.Id, HiddenPoints = HiddenLivePoints() });
    }

    private void ShowTrack(LiveTrack track, LiveSettings settings)
    {
        _liveTrack = track;
        HasLiveTrack = _liveTrack is { Points.Count: > 0 };
        foreach (LiveIntermediateOption option in LiveIntermediates) _shownPoints[option.Id] = option.Shown;
        LiveIntermediates.Clear();

        LiveLapPoints.Clear();
        foreach (LiveTrackPoint point in _liveTrack?.Points ?? [])
        {
            LiveLapPoints.Add(new LiveLapOption(point.Id, point.Name));
            if (!_shownPoints.ContainsKey(point.Id)) _shownPoints[point.Id] = !settings.HiddenPoints.Contains(point.Id);
        }

        // Empty until a track is chosen; then the saved point, or the green line, or the first point.
        SelectedLiveLap = LiveLapPoints.FirstOrDefault(x => x.Id == settings.LapPoint)
            ?? LiveLapPoints.FirstOrDefault(x => LiveSplitPoints.IsGreen(x.Label))
            ?? LiveLapPoints.FirstOrDefault();
        ShowIntermediates();
    }

    partial void OnSelectedLiveLapChanged(LiveLapOption value) => ShowIntermediates();

    /// <summary>Lists the track's points, leaving out the one that triggers laps.</summary>
    private void ShowIntermediates()
    {
        foreach (LiveIntermediateOption option in LiveIntermediates) _shownPoints[option.Id] = option.Shown;
        LiveIntermediates.Clear();

        Guid? lap = SelectedLiveLap?.Id;
        foreach (LiveTrackPoint point in _liveTrack?.Points ?? [])
        {
            if (point.Id == lap) continue;
            LiveIntermediates.Add(new LiveIntermediateOption(point.Id, point.Name, _shownPoints.GetValueOrDefault(point.Id, true)));
        }
    }

    /// <summary>Hidden points of this track as chosen, and those of other tracks as they were.</summary>
    private HashSet<Guid> HiddenLivePoints()
    {
        foreach (LiveIntermediateOption option in LiveIntermediates) _shownPoints[option.Id] = option.Shown;
        HashSet<Guid> hidden = [.. _liveSettings.HiddenPoints.Where(x => !_shownPoints.ContainsKey(x))];
        hidden.UnionWith(_shownPoints.Where(x => !x.Value).Select(x => x.Key));
        return hidden;
    }

    [RelayCommand]
    public async Task SignIn()
    {
        LiveMessage = string.Empty;
        try
        {
            await LiveHelper.SignInAsync();
        }
        catch (Exception e) when (e is SignInRefusedException or System.Net.Http.HttpRequestException)
        {
            LiveMessage = AppResources.LiveSignInFailed;
        }
        await LoadLiveAccountAsync(_liveSettings);
        await LoadLiveFacilitiesAsync();
    }

    [RelayCommand]
    public async Task SignOut()
    {
        LiveHelper.Account.SignOut();
        ShowRider(null);
        await LoadLiveAccountAsync(_liveSettings with { RiderId = null, RiderName = null });
    }

    private LiveSettings _liveSettings = LiveSettings.Default;

    /// <summary>Shows who is signed in and the riders they may follow, keeping the chosen rider.</summary>
    private async Task LoadLiveAccountAsync(LiveSettings settings)
    {
        await LiveHelper.Account.LoadAsync();
        VeloTimeTokens tokens = LiveHelper.Account.Tokens;
        IsSignedIn = tokens is not null;
        SignedInText = IsSignedIn ? string.Format(AppResources.LiveSignedInAs, tokens.Name) : string.Empty;

        Guid? chosen = SelectedLiveRider is not null ? SelectedLiveRider.Id : settings.RiderId;
        LiveRiders.Clear();
        LiveRiders.Add(new LiveRiderOption(null, AppResources.LiveRiderMe));
        if (settings.RiderId is Guid saved)
        {
            LiveRiders.Add(new LiveRiderOption(saved, settings.RiderName ?? string.Empty));
        }
        ShowRider(LiveRiders.FirstOrDefault(x => x.Id == chosen) ?? LiveRiders[0]);

        if (!IsSignedIn) return;

        try
        {
            IReadOnlyList<CoachedRider> riders = await LiveHelper.Client.GetCoachedRidersAsync(default);
            foreach (CoachedRider rider in riders.Where(x => LiveRiders.All(y => y.Id != x.UserId)))
            {
                LiveRiders.Add(new LiveRiderOption(rider.UserId, rider.ProfileName));
            }
            // Names from VeloTime replace the saved one.
            foreach (CoachedRider rider in riders)
            {
                int index = LiveRiders.ToList().FindIndex(x => x.Id == rider.UserId);
                if (index > 0 && LiveRiders[index].Name != rider.ProfileName)
                {
                    bool selected = SelectedLiveRider?.Id == rider.UserId;
                    LiveRiders[index] = new LiveRiderOption(rider.UserId, rider.ProfileName);
                    if (selected) ShowRider(LiveRiders[index]);
                }
            }
            ShowRider(LiveRiders.FirstOrDefault(x => x.Id == chosen) ?? LiveRiders[0]);
        }
        catch (Exception e) when (e is LiveFeedException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException)
        {
            // Offline or not a coach: only the saved rider and Me are offered.
        }
    }

    public void InitSettings()
    {
        CloseColorSheet();

        TimingSettings settings = SettingsHelper.GetTimingSettings();
        Monochrome = settings.Monochrome;
        ColorAbove = settings.Above;
        ColorWithin = settings.Within;
        ColorBelow = settings.Below;

        TimingTarget target = TimingTargetHelper.GetTimingTarget();

        Target = target.Target.TotalSeconds;
        ToleranceOver = target.ToleranceOver.TotalSeconds;
        ToleranceUnder = target.ToleranceUnder.TotalSeconds;

        int months = SettingsHelper.GetHistoryRetentionMonths();
        SelectedRetention = RetentionOptions.FirstOrDefault(x => x.Months == months) ?? RetentionOptions[0];

        _liveSettings = LiveHelper.GetSettings();
        _gating = true;
        LiveEnabled = _liveSettings.Enabled;
        _gating = false;
        LiveMessage = LiveHelper.Allows(_liveSettings) ? string.Empty : AppResources.LiveSubscriptionEnded;
        ShowSubscription();
        _ = LiveHelper.Store.RefreshAsync(default);
        _shownPoints.Clear();
        LiveIntermediates.Clear();
        LoadLiveTrack(_liveSettings);
        if (LiveFacilities.Count > 0)
        {
            _showingFacility = true;
            SelectedLiveFacility = LiveFacilities.FirstOrDefault(x => x.Id == _liveTrack?.FacilityId);
            _showingFacility = false;
        }
        _ = LoadLiveFacilitiesAsync(refresh: true);
        ShowRider(null);
        _ = LoadLiveAccountAsync(_liveSettings);
    }

    [RelayCommand]
    public async Task Save()
    {
        CloseColorSheet();

        TimingTarget target = new()
        {
            Target = TimeSpan.FromSeconds(Target),
            ToleranceOver = TimeSpan.FromSeconds(ToleranceOver),
            ToleranceUnder = TimeSpan.FromSeconds(ToleranceUnder)
        };

        bool targetChanged = target != TimingTargetHelper.GetTimingTarget();
        if (targetChanged)
        {
            TimingTargetHelper.SaveTimingTarget(target);
        }

        TimingSettings settings = new(Monochrome, ColorAbove, ColorWithin, ColorBelow);
        if (!SameSettings(settings, SettingsHelper.GetTimingSettings()))
        {
            SettingsHelper.SaveTimingSettings(settings);
            WeakReferenceMessenger.Default.Send(new SettingsChangedMessage(SettingsHelper.GetTimingSettings()));
        }

        int retentionMonths = SelectedRetention?.Months ?? 0;
        if (retentionMonths != SettingsHelper.GetHistoryRetentionMonths())
        {
            SettingsHelper.SaveHistoryRetentionMonths(retentionMonths);
            SessionHistoryHelper.Prune(SettingsHelper.GetHistoryCutoff());
        }

        LiveSettings live = new(
            LiveEnabled,
            SelectedLiveRider?.Id,
            SelectedLiveRider?.Id is null ? null : SelectedLiveRider.Name,
            SelectedLiveLap?.Id,
            HiddenLivePoints());
        if (_liveTrack is not null && _liveTrack != LiveHelper.GetTrack())
        {
            LiveHelper.SaveTrack(_liveTrack);
        }
        if (live != LiveHelper.GetSettings())
        {
            LiveHelper.SaveSettings(live);
            WeakReferenceMessenger.Default.Send(new LiveSettingsChangedMessage(LiveHelper.GetSettings()));
        }

        // The timing page keeps a running session and applies the new target to it.
        if (targetChanged)
        {
            WeakReferenceMessenger.Default.Send(new TimingTargetChangedMessage(target));
        }

        await Shell.Current.GoToAsync("//PursuitTimer/Timing");
    }

    [RelayCommand]
    public void ResetColors()
    {
        ColorAbove = TimingSettings.Default.Above;
        ColorWithin = TimingSettings.Default.Within;
        ColorBelow = TimingSettings.Default.Below;
    }

    private static bool SameSettings(TimingSettings a, TimingSettings b)
    {
        return a.Monochrome == b.Monochrome
            && ColorHelper.SameColor(a.Above, b.Above)
            && ColorHelper.SameColor(a.Within, b.Within)
            && ColorHelper.SameColor(a.Below, b.Below);
    }

    [RelayCommand]
    public async Task Cancel()
    {
        CloseColorSheet();
        await Shell.Current.GoToAsync("//PursuitTimer/Timing");
    }

    internal void Appearing()
    {
        // Back from the paywall: keep what was chosen before it opened.
        if (_paywall is not null)
        {
            if (_paywall.IsCompleted) _paywall = null;
            return;
        }
        InitSettings();
    }

    internal void Disappearing()
    {
        if (_paywall is { IsCompleted: true }) _paywall = null;
    }
}
