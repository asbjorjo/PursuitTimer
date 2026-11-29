using System.Text.Json;
using static PursuitTimer.Tests.TestData;

namespace PursuitTimer.Tests;

public class TimingSessionStoreTests : TempFolderTest
{
    private readonly MemoryStore _values = new();
    private readonly SessionHistoryStore _history;
    private readonly TimingTargetStore _targets;
    private readonly SettingsStore _settings;
    private readonly TimingSessionStore _store;
    private readonly string _file;

    public TimingSessionStoreTests()
    {
        _file = Path.Combine(Folder, "timingsession.json");
        _history = new SessionHistoryStore(Path.Combine(Folder, "sessions"));
        _targets = new TimingTargetStore(_values);
        _settings = new SettingsStore(_values);
        _store = new TimingSessionStore(_file, _history, _targets, _settings);
    }

    [Fact]
    public void NoFile_GivesNewSessionWithSavedTarget()
    {
        _targets.SaveTimingTarget(Target(12, 0.5));

        TimingSession session = _store.GetTimingSession();

        Assert.False(session.IsRunning);
        Assert.Equal(Target(12, 0.5), session.Target);
    }

    [Fact]
    public void SavedSession_LoadsBack()
    {
        TimingSession session = Session(Target(12), 12, 13);

        _store.SaveTimingSession(session);
        TimingSession loaded = _store.GetTimingSession();

        Assert.Equal(session.StartTime, loaded.StartTime);
        Assert.Equal(session.Splits, loaded.Splits);
    }

    [Fact]
    public void CorruptFile_IsRemovedAndGivesNewSession()
    {
        File.WriteAllText(_file, "{ not json");

        TimingSession session = _store.GetTimingSession();

        Assert.False(session.IsRunning);
        Assert.False(File.Exists(_file));
    }

    [Fact]
    public void NullFile_GivesNewSession()
    {
        File.WriteAllText(_file, "null");

        Assert.False(_store.GetTimingSession().IsRunning);
    }

    [Fact]
    public void Reset_MovesSessionIntoHistoryAndStartsNewOne()
    {
        TimingSession session = Session(Target(12), 12, 13);
        _store.SaveTimingSession(session);
        _targets.SaveTimingTarget(Target(15));

        TimingSession fresh = _store.ResetTimingSession();

        Assert.False(fresh.IsRunning);
        Assert.Equal(Target(15), fresh.Target);
        Assert.False(_store.GetTimingSession().IsRunning);

        SessionSummary archived = Assert.Single(_history.List());
        Assert.Equal(SessionHistoryStore.IdFor(session), archived.Id);
        Assert.Equal(2, archived.SplitCount);
    }

    [Fact]
    public void Reset_WithoutSplitsAddsNothingToHistory()
    {
        _store.SaveTimingSession(Session(Target(12)));

        _store.ResetTimingSession();

        Assert.Empty(_history.List());
    }

    [Fact]
    public void Reset_PrunesOldHistory()
    {
        _history.Archive(Session(DateTime.UtcNow.AddYears(-2), null, 12), null);
        _settings.SaveHistoryRetentionMonths(12);
        TimingSession current = Session(DateTime.UtcNow.AddMinutes(-5), null, 12);
        _store.SaveTimingSession(current);

        _store.ResetTimingSession();

        Assert.Equal([SessionHistoryStore.IdFor(current)], _history.List().Select(x => x.Id));
    }

    [Fact]
    public void SavedFile_IsPlainJson()
    {
        _store.SaveTimingSession(Session(Target(12), 12));

        using JsonDocument json = JsonDocument.Parse(File.ReadAllText(_file));
        Assert.Equal(1, json.RootElement.GetProperty("Splits").GetArrayLength());
    }
}
