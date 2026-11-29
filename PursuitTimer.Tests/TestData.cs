namespace PursuitTimer.Tests;

/// <summary>
/// Shared builders for sessions and targets.
/// </summary>
internal static class TestData
{
    public static readonly DateTime Start = new(2026, 11, 29, 10, 0, 0, DateTimeKind.Utc);

    public static TimingTarget Target(double seconds, double over = 0, double under = 0) => new()
    {
        Target = TimeSpan.FromSeconds(seconds),
        ToleranceOver = TimeSpan.FromSeconds(over),
        ToleranceUnder = TimeSpan.FromSeconds(under),
    };

    /// <summary>
    /// A started session with one split per given lap time, in seconds.
    /// </summary>
    public static TimingSession Session(TimingTarget target, params double[] laps)
    {
        return Session(Start, target, laps);
    }

    public static TimingSession Session(DateTime start, TimingTarget target, params double[] laps)
    {
        TimingSession session = new() { Target = target ?? new TimingTarget() };
        session.AddSplit(start);

        DateTime time = start;
        foreach (double lap in laps)
        {
            time = time.AddSeconds(lap);
            session.AddSplit(time);
        }

        return session;
    }
}

/// <summary>
/// An in-memory stand-in for MAUI Preferences.
/// </summary>
internal sealed class MemoryStore : IKeyValueStore
{
    public Dictionary<string, object> Values { get; } = [];

    public T Get<T>(string key, T defaultValue) =>
        Values.TryGetValue(key, out object value) ? (T)value : defaultValue;

    public void Set<T>(string key, T value) => Values[key] = value;
}

/// <summary>
/// A fresh folder under the temp directory, deleted after each test.
/// </summary>
public abstract class TempFolderTest : IDisposable
{
    protected string Folder { get; } = Path.Combine(Path.GetTempPath(), "pursuittimer-tests", Guid.NewGuid().ToString("N"));

    protected TempFolderTest()
    {
        Directory.CreateDirectory(Folder);
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder)) Directory.Delete(Folder, recursive: true);
        GC.SuppressFinalize(this);
    }
}
