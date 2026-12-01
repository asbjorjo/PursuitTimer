namespace PursuitTimer.Live;

// The JSON shapes of VeloTime's live rider API (camelCase, SI units, UTC):
// https://github.com/asbjorjo/VeloTimer/blob/v2/docs/app-developer-guide.md

/// <summary>A statistics item ridden in a session.</summary>
public sealed record LiveSessionItem(Guid StatisticsItemId, string Name);

/// <summary>Summary of a rider's riding session.</summary>
public sealed record LiveSessionSummary(
    Guid Id,
    Guid FacilityId,
    DateTimeOffset TimeStart,
    DateTimeOffset TimeEnd,
    TimeSpan TimeOnTrack,
    TimeSpan MovingTime,
    double DistanceMetres,
    double? AverageSpeed,
    double? MaxSpeed,
    int ValidEntryCount,
    IReadOnlyList<LiveSessionItem> Items);

/// <summary>
/// Two consecutive passings of the rider: a split between timing points, or a full lap when
/// both points are the same. Distance is metres, speed metres per second.
/// </summary>
public sealed record LiveSample(
    Guid Id,
    Guid RiderId,
    Guid SessionId,
    Guid CoursePointStartId,
    Guid CoursePointEndId,
    DateTimeOffset TimeStart,
    DateTimeOffset TimeEnd,
    TimeSpan Duration,
    double DistanceMetres,
    double Speed,
    double? ClosedLoopDistanceMetres);

/// <summary>One result of the rider for a statistics item, such as a 250 m lap.</summary>
public sealed record LiveEntry(
    Guid Id,
    Guid RiderId,
    Guid SessionId,
    Guid StatisticsItemId,
    string ItemName,
    double ItemDistanceMetres,
    DateTimeOffset TimeStart,
    DateTimeOffset TimeEnd,
    TimeSpan Duration,
    double Speed,
    double? DistanceMetres,
    bool IsValid);

/// <summary>
/// The rider's live session with its samples and results, oldest first, from
/// <c>GET /me/live/session</c>. <see cref="Latest"/> is the value to pass as <c>since</c> next.
/// </summary>
public sealed record LiveSnapshot(
    LiveSessionSummary Session,
    IReadOnlyList<LiveSample> Samples,
    IReadOnlyList<LiveEntry> Entries,
    DateTimeOffset? Latest);

/// <summary>A coached rider the signed-in coach may follow.</summary>
public sealed record CoachedRider(Guid UserId, string ProfileName, bool IsPublic);

/// <summary>An event of the live stream.</summary>
public abstract record LiveEvent;

/// <summary>The rider's live session changed; a null session means none is live.</summary>
public sealed record LiveSessionChanged(Guid RiderId, LiveSessionSummary Session) : LiveEvent;

/// <summary>A sample is new or changed (changed samples keep their id).</summary>
public sealed record LiveSampleReceived(LiveSample Sample) : LiveEvent;

/// <summary>A result is new or changed (changed results keep their id).</summary>
public sealed record LiveEntryReceived(LiveEntry Entry) : LiveEvent;

/// <summary>Samples or results sent earlier no longer exist.</summary>
public sealed record LiveRevised(Guid RiderId, IReadOnlyList<Guid> RemovedSampleIds, IReadOnlyList<Guid> RemovedEntryIds) : LiveEvent;

/// <summary>Nothing new for a while; the stream is alive.</summary>
public sealed record LiveHeartbeat : LiveEvent;
