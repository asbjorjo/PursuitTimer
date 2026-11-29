using PursuitTimer.Helpers;

namespace PursuitTimer.Storage;

public class SettingsStore
{
    internal const string KeyMonochrome = "Monochrome";
    internal const string KeyHistoryRetentionMonths = "HistoryRetentionMonths";
    internal const string KeyColorAbove = "ColorAbove";
    internal const string KeyColorWithin = "ColorWithin";
    internal const string KeyColorBelow = "ColorBelow";

    private readonly IKeyValueStore _store;
    private readonly TimeProvider _time;

    public SettingsStore(IKeyValueStore store, TimeProvider time = null)
    {
        _store = store;
        _time = time ?? TimeProvider.System;
    }

    public TimingSettings GetTimingSettings()
    {
        TimingSettings defaults = TimingSettings.Default;

        return new TimingSettings(
            GetMonochrome(),
            GetColor(KeyColorAbove, defaults.Above),
            GetColor(KeyColorWithin, defaults.Within),
            GetColor(KeyColorBelow, defaults.Below));
    }

    public void SaveTimingSettings(TimingSettings value)
    {
        SaveMonochrome(value.Monochrome);
        _store.Set(KeyColorAbove, ColorHelper.ToHex(value.Above));
        _store.Set(KeyColorWithin, ColorHelper.ToHex(value.Within));
        _store.Set(KeyColorBelow, ColorHelper.ToHex(value.Below));
    }

    private Color GetColor(string key, Color fallback)
    {
        string hex = _store.Get<string>(key, null);
        return ColorHelper.TryParseHex(hex, out Color color) ? color : fallback;
    }

    public bool GetMonochrome()
    {
        return _store.Get(KeyMonochrome, false);
    }

    public void SaveMonochrome(bool value)
    {
        _store.Set(KeyMonochrome, value);
    }

    /// <summary>
    /// How many months of session history to keep. Zero, the default, means forever.
    /// </summary>
    public int GetHistoryRetentionMonths()
    {
        return _store.Get(KeyHistoryRetentionMonths, 0);
    }

    public void SaveHistoryRetentionMonths(int value)
    {
        _store.Set(KeyHistoryRetentionMonths, value);
    }

    /// <summary>
    /// Sessions that started before this time should be deleted, or null to keep them all.
    /// </summary>
    public DateTime? GetHistoryCutoff()
    {
        int months = GetHistoryRetentionMonths();
        return months > 0 ? _time.GetUtcNow().UtcDateTime.AddMonths(-months) : null;
    }
}
