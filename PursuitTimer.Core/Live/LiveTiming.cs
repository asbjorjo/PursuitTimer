using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

/// <summary>What the timing screen shows in live mode.</summary>
/// <param name="Session">The live session as splits; idle when the rider isn't riding.</param>
/// <param name="NewSession">Another session started: keep the previous one in history first.</param>
/// <param name="Status">The connection.</param>
public sealed record LiveTimingUpdate(TimingSession Session, bool NewSession, LiveFeedStatus Status);

/// <summary>
/// Live mode for the timing screen: follows a rider's live stream and turns it into timing
/// sessions with the rider's split choice and target, naming the timing points as they appear.
/// </summary>
public class LiveTiming
{
    private readonly LiveFeedClient _client;
    private readonly CoursePointNames _names;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private Dictionary<Guid, string> _knownNames = [];

    public LiveTiming(LiveFeedClient client, CoursePointNames names, TimeProvider time = null)
    {
        _client = client;
        _names = names;
        _time = time ?? TimeProvider.System;
    }

    /// <summary>Raised from a background thread.</summary>
    public event EventHandler<LiveTimingUpdate> Updated;

    /// <summary>
    /// Follows the settings' rider until cancelled or the feed stops (sign-in needed, not allowed).
    /// <paramref name="target"/> is read at each update, so a changed target applies at once.
    /// </summary>
    public async Task<LiveFeedStatus> RunAsync(LiveSettings settings, Func<TimingTarget> target, CancellationToken cancellationToken)
    {
        LiveSessionTracker tracker = new(settings.RiderId);
        LiveFeed feed = new(_client, _time);
        LiveFeedStatus status = LiveFeedStatus.Connecting;

        void Publish(bool newSession)
        {
            LiveSplitSource source;
            lock (_gate) source = LiveSplitPoints.Resolve(settings.Splits, _knownNames);
            TimingSession session;
            lock (tracker) session = tracker.ToTimingSession(source, target());
            Updated?.Invoke(this, new LiveTimingUpdate(session, newSession, status));
        }

        feed.StatusChanged += (_, value) =>
        {
            status = value;
            Publish(false);
        };

        feed.SessionChanged += (_, newSession) =>
        {
            Publish(newSession);
            _ = NameNewPointsAsync(tracker, () => Publish(false), cancellationToken);
        };

        return await feed.RunAsync(tracker, cancellationToken);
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
