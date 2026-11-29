namespace PursuitTimer.Storage;

/// <summary>
/// Simple key and value storage. The app backs it with MAUI Preferences;
/// tests use an in-memory store.
/// </summary>
public interface IKeyValueStore
{
    T Get<T>(string key, T defaultValue);

    void Set<T>(string key, T value);
}
