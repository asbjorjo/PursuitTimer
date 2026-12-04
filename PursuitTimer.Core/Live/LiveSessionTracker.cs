namespace PursuitTimer.Live;

/// <summary>A passing at a point that doesn't trigger laps, timed from the last lap passing.</summary>
public sealed record LiveIntermediate(Guid CoursePointId, DateTime Time, TimeSpan SinceLap);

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

    /// <summary>
    /// Passings at or before this time (VeloTime's clock) happened before live timing started and
    /// are not shown, so starting doesn't replay the session so far. Null shows every passing.
    /// </summary>
    public DateTimeOffset? Since { get; set; }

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
    /// The live session as a timing session. With <see cref="LiveSplitSource.Points"/>, the chosen
    /// points trigger laps: the first passing starts the session and each later one adds the whole
    /// time since the previous one as a split. Other points don't split; see <see cref="Intermediate"/>.
    /// With <see cref="LiveSplitSource.Item"/>, each result of the item is a split.
    /// All times are VeloTime's passing times.
    /// </summary>
    public TimingSession ToTimingSession(LiveSplitSource source, TimingTarget target)
    {
        TimingSession session = new() { Target = target ?? new TimingTarget() };

        switch (source)
        {
            case LiveSplitSource.Points points:
                List<Passing> passings = Passings();
                HashSet<Guid> laps = LapPoints(points, passings);
                foreach (Passing passing in passings.Where(x => laps.Contains(x.Point)))
                {
                    session.AddSplit(passing.Time);
                }
                break;

            case LiveSplitSource.Item item:
                foreach (LiveEntry entry in _entries.Values
                    .Where(x => x.StatisticsItemId == item.StatisticsItemId && (Since is null || x.TimeEnd > Since))
                    .OrderBy(x => x.TimeEnd))
                {
                    session.AddSplit(entry.TimeEnd.UtcDateTime, entry.Duration);
                }
                break;
        }

        return session;
    }

    /// <summary>
    /// When the newest passing (hidden points left out) is at another point than the lap points,
    /// the time from the last lap passing to it; otherwise null.
    /// </summary>
    public LiveIntermediate Intermediate(LiveSplitSource source)
    {
        if (source is not LiveSplitSource.Points points) return null;

        List<Passing> passings = Passings();
        HashSet<Guid> laps = LapPoints(points, passings);
        passings = [.. passings.Where(x => laps.Contains(x.Point) || !points.Hidden.Contains(x.Point))];
        if (passings.Count == 0) return null;

        Passing newest = passings[^1];
        if (laps.Contains(newest.Point)) return null;

        Passing lap = passings.LastOrDefault(x => laps.Contains(x.Point));
        return lap is null ? null : new LiveIntermediate(newest.Point, newest.Time, newest.Time - lap.Time);
    }

    private sealed record Passing(Guid Point, DateTime Time);

    /// <summary>
    /// The points the rider passed since <see cref="Since"/>, oldest first. Each sample starts and
    /// ends at a passing, and consecutive samples share one, so duplicates are dropped.
    /// </summary>
    private List<Passing> Passings()
    {
        return [.. _samples.Values
            .SelectMany(x => new[] { (x.CoursePointStartId, x.TimeStart), (x.CoursePointEndId, x.TimeEnd) })
            .Where(x => Since is null || x.Item2 > Since)
            .Select(x => new Passing(x.Item1, x.Item2.UtcDateTime))
            .Distinct()
            .OrderBy(x => x.Time)];
    }

    /// <summary>The chosen points, or when none is known yet, the first point passed.</summary>
    private static HashSet<Guid> LapPoints(LiveSplitSource.Points points, List<Passing> passings)
    {
        if (points.CoursePointIds.Count > 0) return [.. points.CoursePointIds];
        return passings.Count > 0 ? [passings[0].Point] : [];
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
