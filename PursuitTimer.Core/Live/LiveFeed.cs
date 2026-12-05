using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

public enum LiveFeedStatus
{
    /// <summary>Opening the stream.</summary>
    Connecting,
    /// <summary>The stream is open.</summary>
    Connected,
    /// <summary>The stream dropped; waiting before the next try.</summary>
    Reconnecting,
    /// <summary>VeloTime refused the sign-in; sign in again.</summary>
    SignInNeeded,
    /// <summary>The signed-in user may not follow this rider (no longer their coach).</summary>
    NotAllowed,
    /// <summary>The subscription live timing needs is missing, or ended before this session.</summary>
    SubscriptionNeeded,
    /// <summary>Stopped by the app.</summary>
    Stopped,
}

/// <summary>
/// Keeps one rider's live stream open while the app wants it: reconnects with back-off, starts each
/// connection from the whole session (so nothing missed while disconnected is lost), and treats a
/// silent stream as dropped.
/// </summary>
public class LiveFeed
{
    /// <summary>Waits before reconnecting after consecutive failures; the last one repeats.</summary>
    public static readonly IReadOnlyList<TimeSpan> Backoff =
        [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10)];

    /// <summary>Wait after the server ends a stream normally (streams last at most 4 hours).</summary>
    public static readonly TimeSpan ReconnectAfterEnd = TimeSpan.FromSeconds(3);

    /// <summary>The server sends a heartbeat every 15 s; three missed means the stream is gone.</summary>
    public static readonly TimeSpan SilenceTimeout = TimeSpan.FromSeconds(45);

    private readonly LiveFeedClient _client;
    private readonly TimeProvider _time;

    public LiveFeed(LiveFeedClient client, TimeProvider time = null)
    {
        _client = client;
        _time = time ?? TimeProvider.System;
    }

    public LiveFeedStatus Status { get; private set; } = LiveFeedStatus.Stopped;

    public event EventHandler<LiveFeedStatus> StatusChanged;

    /// <summary>
    /// The tracker changed. The argument is true when a new session started, so the previous one
    /// can go to history.
    /// </summary>
    public event EventHandler<bool> SessionChanged;

    /// <summary>
    /// Follows the tracker's rider (null rider: the signed-in rider) until cancelled, the sign-in is
    /// refused, or access is denied. Returns the final status.
    /// </summary>
    public async Task<LiveFeedStatus> RunAsync(LiveSessionTracker tracker, CancellationToken cancellationToken)
    {
        Guid? riderId = tracker.RiderId;
        int failures = 0;
        bool refusedOnce = false;

        while (!cancellationToken.IsCancellationRequested)
        {
            SetStatus(LiveFeedStatus.Connecting);
            TimeSpan wait;

            try
            {
                bool received = await ReadStreamAsync(tracker, riderId, cancellationToken);
                if (received)
                {
                    failures = 0;
                    refusedOnce = false;
                }
                wait = ReconnectAfterEnd;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (LiveFeedException e) when (e.StatusCode == HttpStatusCode.Unauthorized)
            {
                // One retry gets a fresh token; a second refusal needs the user.
                if (refusedOnce) return Finish(LiveFeedStatus.SignInNeeded);
                refusedOnce = true;
                wait = Backoff[0];
            }
            catch (LiveFeedException e) when (e.StatusCode == HttpStatusCode.Forbidden)
            {
                return Finish(LiveFeedStatus.NotAllowed);
            }
            catch (Exception e) when (e is LiveFeedException or HttpRequestException or System.IO.IOException or JsonException or OperationCanceledException)
            {
                // Server errors, 429, network drops, bad data and silent streams: try again later.
                wait = Backoff[Math.Min(failures, Backoff.Count - 1)];
                failures++;
            }

            SetStatus(LiveFeedStatus.Reconnecting);

            try
            {
                await Task.Delay(wait, _time, cancellationToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }

        return Finish(LiveFeedStatus.Stopped);
    }

    /// <summary>Reads one connection. Returns true when it delivered any event.</summary>
    private async Task<bool> ReadStreamAsync(LiveSessionTracker tracker, Guid? riderId, CancellationToken cancellationToken)
    {
        using CancellationTokenSource silence = new(SilenceTimeout, _time);
        using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, silence.Token);

        bool first = true;
        await foreach (LiveEvent liveEvent in _client.StreamAsync(riderId, null, linked.Token))
        {
            silence.CancelAfter(SilenceTimeout);

            if (first)
            {
                // A new connection sends the whole session again: start from it.
                first = false;
                SetStatus(LiveFeedStatus.Connected);
                lock (tracker) tracker.Resync();
            }

            bool changed;
            bool newSession;
            // Readers on other threads lock the tracker too.
            lock (tracker) changed = tracker.Apply(liveEvent, out newSession);

            if (changed)
            {
                SessionChanged?.Invoke(this, newSession);
            }
        }

        return !first;
    }

    private LiveFeedStatus Finish(LiveFeedStatus status)
    {
        SetStatus(status);
        return status;
    }

    private void SetStatus(LiveFeedStatus status)
    {
        if (Status == status) return;
        Status = status;
        StatusChanged?.Invoke(this, status);
    }
}
