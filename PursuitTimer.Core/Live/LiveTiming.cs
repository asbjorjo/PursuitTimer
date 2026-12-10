using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

/// <summary>What the timing screen shows in live mode.</summary>
/// <param name="Session">The live session as splits; idle when the rider isn't riding.</param>
/// <param name="NewSession">Another session started: keep the previous one in history first.</param>
/// <param name="Status">The connection.</param>
/// <param name="Intermediate">The newest passing when it is at a point that doesn't trigger laps.</param>
public sealed record LiveTimingUpdate(TimingSession Session, bool NewSession, LiveFeedStatus Status, LiveIntermediate Intermediate = null);

/// <summary>
/// Live mode for the timing screen: follows a rider's live stream and turns it into timing
/// sessions with the rider's split choice and target, naming the timing points as they appear.
/// </summary>
public class LiveTiming
{
    private readonly LiveFeedClient _client;
    private readonly CoursePointNames _names;
    private readonly TimeProvider _time;
    private readonly IEntitlements _entitlements;
    private readonly object _gate = new();
    private Dictionary<Guid, string> _knownNames = [];
    private (LiveSettings Settings, DateTimeOffset? Since)? _started;
    private Guid? _trackFacility;
    private LiveTrack _track;

    /// <param name="entitlements">What the user has paid for; null lets every run through.</param>
    public LiveTiming(LiveFeedClient client, CoursePointNames names, TimeProvider time = null, IEntitlements entitlements = null)
    {
        _client = client;
        _names = names;
        _time = time ?? TimeProvider.System;
        _entitlements = entitlements;
    }

    private bool Allowed(LiveSettings settings) => _entitlements is null || LiveGate.Allows(_entitlements, settings);

    /// <summary>Raised from a background thread.</summary>
    public event EventHandler<LiveTimingUpdate> Updated;

    /// <summary>The timing points of the facility being ridden were read. Raised from a background thread.</summary>
    public event EventHandler<LiveTrack> TrackFound;

    /// <summary>
    /// Follows the settings' rider until cancelled or the feed stops (sign-in needed, not allowed).
    /// <paramref name="target"/> is read at each update, so a changed target applies at once.
    /// Only passings after the start show. With <paramref name="resume"/>, such as back from the
    /// background, the previous start with the same settings still counts.
    /// Without the subscription the settings need it doesn't start; a subscription that ends while
    /// riding stops it when the next session starts, never mid-ride.
    /// </summary>
    public async Task<LiveFeedStatus> RunAsync(LiveSettings settings, Func<TimingTarget> target, bool resume, CancellationToken cancellationToken)
    {
        if (!Allowed(settings)) return LiveFeedStatus.SubscriptionNeeded;

        using CancellationTokenSource ended = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        bool lapsed = false;
        LiveSessionTracker tracker = new(settings.RiderId);
        LiveFeed feed = new(_client, _time);
        LiveFeedStatus status = LiveFeedStatus.Connecting;

        void Publish(bool newSession)
        {
            Guid? facility;
            lock (tracker) facility = tracker.Session?.FacilityId;
            LiveSplitSource source;
            lock (_gate)
            {
                // On a known track, its points; a lap point from another track doesn't apply.
                IReadOnlyDictionary<Guid, string> names = _track is not null && _track.FacilityId == facility
                    ? _track.Points.ToDictionary(x => x.Id, x => x.Name)
                    : _knownNames;
                source = LiveSplitPoints.Resolve(settings, names);
            }
            TimingSession session;
            LiveIntermediate intermediate;
            lock (tracker)
            {
                session = tracker.ToTimingSession(source, target());
                intermediate = tracker.Intermediate(source);
            }
            Updated?.Invoke(this, new LiveTimingUpdate(session, newSession, status, intermediate));
        }

        feed.StatusChanged += (_, value) =>
        {
            if (lapsed) return;
            status = value;
            Publish(false);
        };

        feed.SessionChanged += (_, newSession) =>
        {
            if (lapsed) return;
            if (newSession && !Allowed(settings))
            {
                lapsed = true;
                ended.Cancel();
                return;
            }
            Publish(newSession);
            _ = FindTrackAsync(tracker, () => Publish(false), cancellationToken);
            _ = NameNewPointsAsync(tracker, () => Publish(false), cancellationToken);
        };

        (LiveSettings Settings, DateTimeOffset? Since)? started;
        lock (_gate) started = _started;
        if (resume && started is { } previous && previous.Settings == settings)
        {
            tracker.Since = previous.Since;
        }
        else
        {
            tracker.Since = await StartedAsync(settings.RiderId, cancellationToken);
            lock (_gate) _started = (settings, tracker.Since);
        }

        LiveFeedStatus end = await feed.RunAsync(tracker, ended.Token);
        return lapsed && !cancellationToken.IsCancellationRequested ? LiveFeedStatus.SubscriptionNeeded : end;
    }

    /// <summary>
    /// The newest passing so far, by VeloTime's clock, so only passings after it show. Null when the
    /// rider isn't riding, or VeloTime can't say now (then the session so far shows).
    /// </summary>
    private async Task<DateTimeOffset?> StartedAsync(Guid? riderId, CancellationToken cancellationToken)
    {
        try
        {
            LiveSnapshot snapshot = await _client.GetSnapshotAsync(riderId, null, cancellationToken);
            return snapshot?.Latest;
        }
        catch (Exception e) when (e is LiveFeedException or System.Net.Http.HttpRequestException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    /// <summary>Reads the points of the facility being ridden, once per facility.</summary>
    private async Task FindTrackAsync(LiveSessionTracker tracker, Action republish, CancellationToken cancellationToken)
    {
        Guid? facility;
        lock (tracker) facility = tracker.Session?.FacilityId;
        if (facility is not Guid id || id == Guid.Empty) return;
        lock (_gate)
        {
            if (_trackFacility == id) return;
            _trackFacility = id;
        }

        LiveTrack track;
        try
        {
            track = await _names.GetTrackAsync(id, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            track = null;
        }

        if (track is null)
        {
            // Tried again with the next passing.
            lock (_gate) if (_trackFacility == id) _trackFacility = null;
            return;
        }

        lock (_gate)
        {
            _knownNames = new Dictionary<Guid, string>(_knownNames.Where(x => track.Points.All(y => y.Id != x.Key))
                .Concat(track.Points.Select(x => new KeyValuePair<Guid, string>(x.Id, x.Name))));
            _track = track;
        }
        TrackFound?.Invoke(this, track);
        republish();
    }

    private async Task NameNewPointsAsync(LiveSessionTracker tracker, Action republish, CancellationToken cancellationToken)
    {
        List<Guid> points;
        lock (tracker) points = [.. tracker.Samples.SelectMany(x => new[] { x.CoursePointStartId, x.CoursePointEndId }).Distinct()];
        List<Guid> unknown;
        lock (_gate) unknown = [.. points.Where(x => !_knownNames.ContainsKey(x))];
        if (unknown.Count == 0) return;

        try
        {
            IReadOnlyDictionary<Guid, string> names = await _names.GetAsync(unknown, cancellationToken);
            bool added;
            lock (_gate)
            {
                int before = _knownNames.Count;
                _knownNames = new Dictionary<Guid, string>(_knownNames.Concat(names.Where(x => !_knownNames.ContainsKey(x.Key))));
                added = _knownNames.Count > before;
            }
            if (added) republish();
        }
        catch (OperationCanceledException)
        {
        }
    }
}
