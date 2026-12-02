namespace PursuitTimer.Live;

/// <summary>
/// Holds one rider's live session as the stream describes it, and turns it into a
/// <see cref="TimingSession"/> for the timing screen.
/// </summary>
/// <remarks>
/// The session is rebuilt from all rows each time, so late passings and revisions that change
/// earlier splits come out right without patching splits in place.
/// </remarks>
public class LiveSessionTracker
{
    private readonly Dictionary<Guid, LiveSample> _samples = [];
    private readonly Dictionary<Guid, LiveEntry> _entries = [];

    public LiveSessionTracker(Guid? riderId = null)
    {
        RiderId = riderId;
    }

    /// <summary>The rider followed, or null to take the first rider seen (the signed-in rider's own stream).</summary>
    public Guid? RiderId { get; private set; }

    /// <summary>The live session, or null when the rider is not riding.</summary>
    public LiveSessionSummary Session { get; private set; }

    public IReadOnlyCollection<LiveSample> Samples => _samples.Values;

    public IReadOnlyCollection<LiveEntry> Entries => _entries.Values;

    /// <summary>The end time of the newest row, for <c>Last-Event-ID</c>.</summary>
    public DateTimeOffset? Latest { get; private set; }

    /// <summary>Forgets everything, as before a fresh connection that sends the whole session again.</summary>
    public void Reset()
    {
        Session = null;
        Latest = null;
        _samples.Clear();
        _entries.Clear();
    }

    /// <summary>
    /// Forgets the rows but keeps the session, before a new connection sends them all again.
    /// Keeping the session lets a different session on the new connection count as a new one.
    /// </summary>
    public void Resync()
    {
        Latest = null;
        _samples.Clear();
        _entries.Clear();
    }

    /// <summary>
    /// Applies one stream event. Returns true when the splits may have changed, and
    /// <paramref name="newSession"/> true when another session started (keep the old one in history).
    /// </summary>
    public bool Apply(LiveEvent liveEvent, out bool newSession)
    {
        newSession = false;

        switch (liveEvent)
        {
            case LiveSessionChanged changed when IsFollowed(changed.RiderId):
                if (changed.Session?.Id != Session?.Id)
                {
                    newSession = Session is not null && changed.Session is not null;
                    _samples.Clear();
                    _entries.Clear();
                    Latest = null;
                }
                Session = changed.Session;
                return true;

            case LiveSampleReceived received when IsFollowed(received.Sample.RiderId) && BelongsToSession(received.Sample.SessionId):
                _samples[received.Sample.Id] = received.Sample;
                Advance(received.Sample.TimeEnd);
                return true;

            case LiveEntryReceived received when IsFollowed(received.Entry.RiderId) && BelongsToSession(received.Entry.SessionId):
                _entries[received.Entry.Id] = received.Entry;
                Advance(received.Entry.TimeEnd);
                return true;

            case LiveRevised revised when IsFollowed(revised.RiderId):
                bool removed = false;
                foreach (Guid id in revised.RemovedSampleIds) removed |= _samples.Remove(id);
                foreach (Guid id in revised.RemovedEntryIds) removed |= _entries.Remove(id);
                return removed;

            default:
                return false;
        }
    }

    /// <summary>Replaces the state with a snapshot read from <c>/live/session</c>.</summary>
    public void Apply(LiveSnapshot snapshot)
    {
        Reset();
        if (snapshot is null) return;

        Session = snapshot.Session;
        foreach (LiveSample sample in snapshot.Samples) _samples[sample.Id] = sample;
        foreach (LiveEntry entry in snapshot.Entries) _entries[entry.Id] = entry;
        Latest = snapshot.Latest;
    }

    /// <summary>
    /// The live session as a timing session: it starts at the first chosen passing (or the first
    /// result's start) and has one split per later passing (or result).
    /// </summary>
    public TimingSession ToTimingSession(LiveSplitSource source, TimingTarget target)
    {
        TimingSession session = new() { Target = target ?? new TimingTarget() };

        switch (source)
        {
            case LiveSplitSource.Points points:
                foreach (DateTime passing in Passings(points))
                {
                    session.AddSplit(passing);
                }
                break;

            case LiveSplitSource.Item item:
                foreach (LiveEntry entry in _entries.Values
                    .Where(x => x.StatisticsItemId == item.StatisticsItemId)
                    .OrderBy(x => x.TimeEnd))
                {
                    session.AddSplit(entry.TimeEnd.UtcDateTime, entry.Duration);
                }
                break;
        }

        return session;
    }

    /// <summary>
    /// Times the rider passed the chosen points, oldest first. Each sample starts and ends at a
    /// passing, and consecutive samples share one, so duplicates are dropped.
    /// </summary>
    private IEnumerable<DateTime> Passings(LiveSplitSource.Points points)
    {
        return _samples.Values
            .SelectMany(x => new[] { (x.CoursePointStartId, x.TimeStart), (x.CoursePointEndId, x.TimeEnd) })
            .Where(x => points.Includes(x.Item1))
            .Select(x => x.Item2.UtcDateTime)
            .Distinct()
            .Order();
    }

    private bool IsFollowed(Guid riderId)
    {
        RiderId ??= riderId;
        return RiderId == riderId;
    }

    private bool BelongsToSession(Guid sessionId) => Session is null || Session.Id == sessionId;

    private void Advance(DateTimeOffset end)
    {
        if (Latest is null || end > Latest) Latest = end;
    }
}
