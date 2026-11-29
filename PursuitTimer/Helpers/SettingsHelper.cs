namespace PursuitTimer.Helpers;

public static class SettingsHelper
{
    private static readonly IPreferences _preferences = Preferences.Default;
    private const string SharedName = "me.veloti.pursuittimer";

    private const string KeyMonochrome = "Monochrome";
    private const string KeyHistoryRetentionMonths = "HistoryRetentionMonths";
    private const string KeyColorAbove = "ColorAbove";
    private const string KeyColorWithin = "ColorWithin";
    private const string KeyColorBelow = "ColorBelow";

    public static TimingSettings GetTimingSettings()
    {
        TimingSettings defaults = TimingSettings.Default;

        return new TimingSettings(
            GetMonochrome(),
            GetColor(KeyColorAbove, defaults.Above),
            GetColor(KeyColorWithin, defaults.Within),
            GetColor(KeyColorBelow, defaults.Below));
    }

    public static void SaveTimingSettings(TimingSettings value)
    {
        SaveMonochrome(value.Monochrome);
        _preferences.Set(KeyColorAbove, ColorHelper.ToHex(value.Above));
        _preferences.Set(KeyColorWithin, ColorHelper.ToHex(value.Within));
        _preferences.Set(KeyColorBelow, ColorHelper.ToHex(value.Below));
    }

    private static Color GetColor(string key, Color fallback)
    {
        string hex = _preferences.Get<string>(key, null);
        return ColorHelper.TryParseHex(hex, out Color color) ? color : fallback;
    }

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
