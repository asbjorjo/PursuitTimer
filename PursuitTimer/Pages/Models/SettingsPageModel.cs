using CommunityToolkit.Mvvm.Messaging.Messages;
using PursuitTimer.Helpers;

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
