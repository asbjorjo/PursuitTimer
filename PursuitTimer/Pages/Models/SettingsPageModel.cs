using CommunityToolkit.Mvvm.Messaging.Messages;
using PursuitTimer.Helpers;

namespace PursuitTimer.Pages.Models;

public partial class SettingsPageModel : ObservableObject
{
    [ObservableProperty]
    public partial bool Monochrome { get; set; } = false;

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
        Monochrome = SettingsHelper.GetMonochrome();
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

        TimingTargetHelper.SaveTimingTarget(target);
        if (Monochrome != SettingsHelper.GetMonochrome())
        {
            SettingsHelper.SaveMonochrome(Monochrome);
            WeakReferenceMessenger.Default.Send(new SettingsChangedMessage(new TimingSettings(Monochrome)));
        }

        int retentionMonths = SelectedRetention?.Months ?? 0;
        if (retentionMonths != SettingsHelper.GetHistoryRetentionMonths())
        {
            SettingsHelper.SaveHistoryRetentionMonths(retentionMonths);
            SessionHistoryHelper.Prune(SettingsHelper.GetHistoryCutoff());
        }

        WeakReferenceMessenger.Default.Send(new TimingTargetChangedMessage(target));
        await Shell.Current.GoToAsync("//PursuitTimer/Timing");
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
