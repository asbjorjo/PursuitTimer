using System.Text.Json;
using static PursuitTimer.Tests.TestData;

namespace PursuitTimer.Tests;

public class SessionHistoryStoreTests : TempFolderTest
{
    private readonly SessionHistoryStore _store;
    private readonly string _historyFolder;

    public SessionHistoryStoreTests()
    {
        _historyFolder = Path.Combine(Folder, "sessions");
        _store = new SessionHistoryStore(_historyFolder);
    }

    private string LiveFile(TimingSession session)
    {
        string path = Path.Combine(Folder, "timingsession.json");
        File.WriteAllText(path, JsonSerializer.Serialize(session));
        return path;
    }

    private string HistoryFile(string id) => Path.Combine(_historyFolder, id + ".json");

    [Fact]
    public void IdFor_IsUtcStartTime()
    {
        TimingSession session = Session(new DateTime(2026, 3, 4, 5, 6, 7, 89, DateTimeKind.Utc), null, 10);

        Assert.Equal("20260304-050607089", SessionHistoryStore.IdFor(session));
    }

    [Fact]
    public void List_IsEmptyWhenFolderIsMissing()
    {
        Assert.Empty(_store.List());
    }

    [Fact]
    public void Archive_MovesLiveFileIntoHistory()
    {
        TimingSession session = Session(Target(12), 12, 13);
        string live = LiveFile(session);

        _store.Archive(session, live);

        Assert.False(File.Exists(live));
        Assert.True(File.Exists(HistoryFile(SessionHistoryStore.IdFor(session))));
    }

    [Fact]
    public void Archive_WritesCopyWhenThereIsNoFileToMove()
    {
        TimingSession session = Session(Target(12), 12, 13);

        _store.Archive(session, Path.Combine(Folder, "missing.json"));

        TimingSession loaded = _store.Load(SessionHistoryStore.IdFor(session));
        Assert.NotNull(loaded);
        Assert.Equal(session.Splits, loaded.Splits);
    }

    [Fact]
    public void Archive_SkipsSessionWithoutSplits()
    {
        TimingSession session = Session(Target(12));
        string live = LiveFile(session);

        _store.Archive(session, live);
        _store.Archive(null, live);

        Assert.True(File.Exists(live));
        Assert.Empty(_store.List());
    }

    [Fact]
    public void Archive_SameSessionTwiceReplacesIt()
    {
        TimingSession session = Session(null, 12);
        _store.Archive(session, LiveFile(session));

        session.AddSplit(session.Splits[^1].Time.AddSeconds(11));
        _store.Archive(session, LiveFile(session));

        SessionSummary summary = Assert.Single(_store.List());
        Assert.Equal(2, summary.SplitCount);
    }

    [Fact]
    public void List_SummarizesNewestFirst()
    {
        TimingSession older = Session(Start, Target(12), 12, 13);
        TimingSession newer = Session(Start.AddDays(1), null, 10, 10, 10);
        _store.Archive(older, null);
        _store.Archive(newer, null);

        IReadOnlyList<SessionSummary> list = _store.List();

        Assert.Equal([SessionHistoryStore.IdFor(newer), SessionHistoryStore.IdFor(older)], list.Select(x => x.Id));
        Assert.Equal(3, list[0].SplitCount);
        Assert.Equal(TimeSpan.FromSeconds(30), list[0].Total);
        Assert.False(list[0].HasTarget);
        Assert.Equal(TimeSpan.FromSeconds(25), list[1].Total);
        Assert.Equal(TimeSpan.FromSeconds(12), list[1].Target);
        Assert.Equal(older.StartTime, list[1].StartTime);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"Splits\":null}")]
    [InlineData("{\"Splits\":[null],\"StartTime\":\"2026-11-29T10:00:00Z\",\"Target\":{}}")]
    [InlineData("{\"Splits\":[],\"StartTime\":\"2026-11-29T10:00:00Z\",\"Target\":null}")]
    [InlineData("null")]
    public void List_SkipsUnreadableFilesWithoutDeletingThem(string content)
    {
        Directory.CreateDirectory(_historyFolder);
        string bad = HistoryFile("20260101-000000000");
        File.WriteAllText(bad, content);
        TimingSession good = Session(null, 12);
        _store.Archive(good, null);

        SessionSummary summary = Assert.Single(_store.List());

        Assert.Equal(SessionHistoryStore.IdFor(good), summary.Id);
        Assert.True(File.Exists(bad));
    }

    [Fact]
    public void List_SkipsFilesNotNamedByStartTime()
    {
        Directory.CreateDirectory(_historyFolder);
        File.WriteAllText(Path.Combine(_historyFolder, "other.json"), JsonSerializer.Serialize(Session(null, 12)));

        Assert.Empty(_store.List());
    }

    [Fact]
    public void Load_ReturnsNullForUnknownId()
    {
        Assert.Null(_store.Load("20260101-000000000"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("../timingsession")]
    [InlineData("..\\timingsession")]
    [InlineData("20260101-000000000/../../x")]
    [InlineData("not-an-id")]
    public void LoadAndDelete_RejectIdsThatAreNotStartTimes(string id)
    {
        // A file outside the history folder that a traversal would reach.
        TimingSession session = Session(null, 12);
        string live = LiveFile(session);

        Assert.Null(_store.Load(id));
        _store.Delete(id);

        Assert.True(File.Exists(live));
    }

    [Fact]
    public void Delete_RemovesOnlyThatSession()
    {
        TimingSession first = Session(Start, null, 12);
        TimingSession second = Session(Start.AddHours(1), null, 12);
        _store.Archive(first, null);
        _store.Archive(second, null);

        _store.Delete(SessionHistoryStore.IdFor(first));

        Assert.Equal([SessionHistoryStore.IdFor(second)], _store.List().Select(x => x.Id));
    }

    [Fact]
    public void Delete_OfMissingSessionDoesNothing()
    {
        _store.Delete("20260101-000000000");
    }

    [Fact]
    public void Prune_DeletesOnlySessionsBeforeCutoff()
    {
        TimingSession old = Session(Start.AddMonths(-2), null, 12);
        TimingSession recent = Session(Start.AddDays(-1), null, 12);
        _store.Archive(old, null);
        _store.Archive(recent, null);

        _store.Prune(Start.AddMonths(-1));

        Assert.Equal([SessionHistoryStore.IdFor(recent)], _store.List().Select(x => x.Id));
    }

    [Fact]
    public void Prune_DeletesOldFilesEvenWhenUnreadable()
    {
        Directory.CreateDirectory(_historyFolder);
        string bad = HistoryFile("20200101-000000000");
        File.WriteAllText(bad, "not json");

        _store.Prune(Start);

        Assert.False(File.Exists(bad));
    }

    [Fact]
    public void Prune_WithNullCutoffKeepsEverything()
    {
        _store.Archive(Session(Start.AddYears(-5), null, 12), null);

        _store.Prune(null);

        Assert.Single(_store.List());
    }

    [Fact]
    public void Prune_WithMissingFolderDoesNothing()
    {
        _store.Prune(Start);

        Assert.False(Directory.Exists(_historyFolder));
    }
}
