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

    public List<LiveSplitOption> LiveSplitOptions { get; } =
    [
        new(LiveSplitChoice.PursuitLines, AppResources.LiveSplitPursuitLines),
        new(LiveSplitChoice.GreenLineLaps, AppResources.LiveSplitGreenLineLaps),
        new(LiveSplitChoice.EveryPoint, AppResources.LiveSplitEveryPoint),
    ];

    [ObservableProperty]
    public partial LiveSplitOption SelectedLiveSplit { get; set; }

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
    }

    [RelayCommand]
    public async Task SignOut()
    {
        LiveHelper.Account.SignOut();
        SelectedLiveRider = null;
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
        SelectedLiveRider = LiveRiders.FirstOrDefault(x => x.Id == chosen) ?? LiveRiders[0];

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
                    if (selected) SelectedLiveRider = LiveRiders[index];
                }
            }
            SelectedLiveRider = LiveRiders.FirstOrDefault(x => x.Id == chosen) ?? LiveRiders[0];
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
        LiveEnabled = _liveSettings.Enabled;
        LiveMessage = string.Empty;
        SelectedLiveSplit = LiveSplitOptions.FirstOrDefault(x => x.Choice == _liveSettings.Splits) ?? LiveSplitOptions[0];
        SelectedLiveRider = null;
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
            SelectedLiveSplit?.Choice ?? LiveSplitChoice.PursuitLines);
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
        InitSettings();
    }
}
