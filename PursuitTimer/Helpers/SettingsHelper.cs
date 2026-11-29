using PursuitTimer.Storage;

namespace PursuitTimer.Helpers;

/// <summary>
/// The app's settings, kept in Preferences. The logic lives in <see cref="SettingsStore"/>.
/// </summary>
public static class SettingsHelper
{
    internal static SettingsStore Store { get; } = new(PreferencesStore.Default);

    public static TimingSettings GetTimingSettings() => Store.GetTimingSettings();

    public static void SaveTimingSettings(TimingSettings value) => Store.SaveTimingSettings(value);

    public static bool GetMonochrome() => Store.GetMonochrome();

    public static void SaveMonochrome(bool value) => Store.SaveMonochrome(value);

    /// <summary>
    /// How many months of session history to keep. Zero, the default, means forever.
    /// </summary>
    public static int GetHistoryRetentionMonths() => Store.GetHistoryRetentionMonths();

    public static void SaveHistoryRetentionMonths(int value) => Store.SaveHistoryRetentionMonths(value);

    /// <summary>
    /// Sessions that started before this time should be deleted, or null to keep them all.
    /// </summary>
    public static DateTime? GetHistoryCutoff() => Store.GetHistoryCutoff();
}
