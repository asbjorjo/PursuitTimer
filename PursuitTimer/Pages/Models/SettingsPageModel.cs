using CommunityToolkit.Mvvm.Messaging.Messages;
using PursuitTimer.Helpers;

namespace PursuitTimer.Pages.Models;

public partial class SettingsPageModel : ObservableObject
{
    [ObservableProperty]
    public partial bool Monochrome { get; set; } = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DuplicateColorWarning), nameof(HasDuplicateColors))]
    public partial Color ColorAbove { get; set; } = TimingSettings.Default.Above;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DuplicateColorWarning), nameof(HasDuplicateColors))]
    public partial Color ColorWithin { get; set; } = TimingSettings.Default.Within;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(DuplicateColorWarning), nameof(HasDuplicateColors))]
    public partial Color ColorBelow { get; set; } = TimingSettings.Default.Below;

    /// <summary>
    /// A short note when two or more states share a color, or empty when they all differ.
    /// Sharing is allowed; this only points it out.
    /// </summary>
    public string DuplicateColorWarning
    {
        get
        {
            bool aboveWithin = ColorHelper.SameColor(ColorAbove, ColorWithin);
            bool aboveBelow = ColorHelper.SameColor(ColorAbove, ColorBelow);
            bool withinBelow = ColorHelper.SameColor(ColorWithin, ColorBelow);

            if (aboveWithin && aboveBelow) return AppResources.ColorsSameAll;
            if (aboveWithin) return AppResources.ColorsSameAboveWithin;
            if (aboveBelow) return AppResources.ColorsSameAboveBelow;
            if (withinBelow) return AppResources.ColorsSameWithinBelow;
            return string.Empty;
        }
    }

    public bool HasDuplicateColors => !string.IsNullOrEmpty(DuplicateColorWarning);

    [ObservableProperty]
    public partial double Target { get; set; }

    [ObservableProperty]
    public partial double ToleranceOver { get; set; }

    [ObservableProperty]
    public partial double ToleranceUnder { get; set; }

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

    public void InitSettings()
    {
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
    }

    [RelayCommand]
    public async Task Save()
    {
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
        await Shell.Current.GoToAsync("//PursuitTimer/Timing");
    }

    internal void Appearing()
    {
        InitSettings();
    }
}
