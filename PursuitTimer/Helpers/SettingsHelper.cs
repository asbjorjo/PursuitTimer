namespace PursuitTimer.Helpers;

public static class SettingsHelper
{
    private static readonly IPreferences _preferences = Preferences.Default;
    private const string SharedName = "me.veloti.pursuittimer";

    private const string KeyMonochrome = "Monochrome";
    private const string KeyHistoryRetentionMonths = "HistoryRetentionMonths";

    public static bool GetMonochrome()
    {
        return _preferences.Get<bool>(KeyMonochrome, false);
    }

    public static void SaveMonochrome(bool value)
    {
        _preferences.Set(KeyMonochrome, value);
    }

    /// <summary>
    /// How many months of session history to keep. Zero, the default, means forever.
    /// </summary>
    public static int GetHistoryRetentionMonths()
    {
        return _preferences.Get<int>(KeyHistoryRetentionMonths, 0);
    }

    public static void SaveHistoryRetentionMonths(int value)
    {
        _preferences.Set(KeyHistoryRetentionMonths, value);
    }

    /// <summary>
    /// Sessions that started before this time should be deleted, or null to keep them all.
    /// </summary>
    public static DateTime? GetHistoryCutoff()
    {
        int months = GetHistoryRetentionMonths();
        return months > 0 ? DateTime.UtcNow.AddMonths(-months) : null;
    }
}
