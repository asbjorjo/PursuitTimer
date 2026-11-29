using PursuitTimer.Storage;

namespace PursuitTimer.Helpers;

/// <summary>
/// Backs the core library's key and value storage with MAUI Preferences.
/// </summary>
public class PreferencesStore : IKeyValueStore
{
    public static PreferencesStore Default { get; } = new(Preferences.Default);

    private readonly IPreferences _preferences;

    public PreferencesStore(IPreferences preferences)
    {
        _preferences = preferences;
    }

    public T Get<T>(string key, T defaultValue) => _preferences.Get(key, defaultValue);

    public void Set<T>(string key, T value) => _preferences.Set(key, value);
}
