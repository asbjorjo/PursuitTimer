using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using PursuitTimer.Live;
using static PursuitTimer.Tests.LiveTestData;

namespace PursuitTimer.Tests;

public class LiveEventParserTests
{
    [Fact]
    public void Sample_FromServerJson()
    {
        // The example in VeloTime's app developer guide.
        const string data = """{"id":"3f0c0000-0000-0000-0000-000000000001","riderId":"8ebd0000-0000-0000-0000-000000000001","sessionId":"1a2b0000-0000-0000-0000-000000000001","coursePointStartId":"77aa0000-0000-0000-0000-00000000000a","coursePointEndId":"77aa0000-0000-0000-0000-00000000000a","timeStart":"2026-11-30T18:03:50.2100000+00:00","timeEnd":"2026-11-30T18:04:12.4120000+00:00","duration":"00:00:22.2020000","distanceMetres":250,"speed":11.26,"closedLoopDistanceMetres":250}""";

        LiveSample sample = Assert.IsType<LiveSampleReceived>(LiveEventParser.Parse("sample", data)).Sample;

        Assert.Equal(Rider, sample.RiderId);
        Assert.Equal(Green, sample.CoursePointStartId);
        Assert.Equal(TimeSpan.FromSeconds(22.202), sample.Duration);
        Assert.Equal(new DateTimeOffset(2026, 11, 30, 18, 4, 12, 412, TimeSpan.Zero), sample.TimeEnd);
        Assert.Equal(250, sample.DistanceMetres);
    }

    [Fact]
    public void Entry_IgnoresFieldsTheAppDoesNotUse()
    {
        const string data = """{"id":"e0e00000-0000-0000-0000-000000000001","riderId":"8ebd0000-0000-0000-0000-000000000001","sessionId":"1a2b0000-0000-0000-0000-000000000001","statisticsItemId":"99990000-0000-0000-0000-000000000250","itemName":"250 m","itemDistanceMetres":250,"timeStart":"2026-11-30T18:00:00+00:00","timeEnd":"2026-11-30T18:00:17.9+00:00","duration":"00:00:17.9000000","speed":13.97,"distanceMetres":250,"isValid":false,"invalidReason":3}""";

        LiveEntry entry = Assert.IsType<LiveEntryReceived>(LiveEventParser.Parse("entry", data)).Entry;

        Assert.Equal(Lap250, entry.StatisticsItemId);
        Assert.False(entry.IsValid);
        Assert.Equal(TimeSpan.FromSeconds(17.9), entry.Duration);
    }

    [Fact]
    public void Session_WithAndWithoutSession()
    {
        LiveSessionChanged live = Assert.IsType<LiveSessionChanged>(LiveEventParser.Parse("session", JsonSerializer.Serialize(new { riderId = Rider, session = Summary() }, Json)));
        LiveSessionChanged none = Assert.IsType<LiveSessionChanged>(LiveEventParser.Parse("session", """{"riderId":"8ebd0000-0000-0000-0000-000000000001","session":null}"""));

        Assert.Equal(SessionId, live.Session.Id);
        Assert.Equal("250 m", Assert.Single(live.Session.Items).Name);
        Assert.Equal(Rider, none.RiderId);
        Assert.Null(none.Session);
    }

    [Fact]
    public void Revised_WithMissingLists()
    {
        LiveRevised revised = Assert.IsType<LiveRevised>(LiveEventParser.Parse("revised", """{"riderId":"8ebd0000-0000-0000-0000-000000000001","removedSampleIds":["5a5a0000-0000-0000-0000-000000000001"]}"""));

        Assert.Single(revised.RemovedSampleIds);
        Assert.Empty(revised.RemovedEntryIds);
    }

    [Fact]
    public void Heartbeat_AndUnknownEvents()
    {
        Assert.IsType<LiveHeartbeat>(LiveEventParser.Parse("heartbeat", "{}"));
        Assert.Null(LiveEventParser.Parse("something-new", "{}"));
    }

    [Fact]
    public void BadJson_Throws()
    {
        Assert.ThrowsAny<JsonException>(() => LiveEventParser.Parse("sample", "not json"));
        Assert.ThrowsAny<JsonException>(() => LiveEventParser.Parse("sample", "null"));
    }
}

public class LiveFeedClientTests
{
    private static (LiveFeedClient, QueueHandler, FixedTokens) Client()
    {
        QueueHandler handler = new();
        FixedTokens tokens = new();
        HttpClient http = new(handler) { BaseAddress = new Uri("https://api.example.test/api/statistics/") };
        return (new LiveFeedClient(http, tokens), handler, tokens);
    }

    [Fact]
    public async Task Stream_ReadsEventsInOrderAndSkipsUnknown()
    {
        (LiveFeedClient client, QueueHandler handler, _) = Client();
        List<LiveSample> samples = PursuitSamples(0, 9, 12);
        handler.Then(Stream(
            SessionEvent(Summary()),
            SampleEvent(samples[0]),
            SseEvent("something-new", new { }),
            SseEvent("heartbeat", new { }),
            SampleEvent(samples[1])));

        List<LiveEvent> events = [];
        await foreach (LiveEvent e in client.StreamAsync(null, null, TestContext.Current.CancellationToken)) events.Add(e);

        Assert.Collection(events,
            e => Assert.IsType<LiveSessionChanged>(e),
            e => Assert.Equal(samples[0], Assert.IsType<LiveSampleReceived>(e).Sample),
            e => Assert.IsType<LiveHeartbeat>(e),
            e => Assert.Equal(samples[1], Assert.IsType<LiveSampleReceived>(e).Sample));
    }

    [Fact]
    public async Task Stream_SendsTokenAcceptAndLastEventId()
    {
        (LiveFeedClient client, QueueHandler handler, _) = Client();
        handler.Then(Stream());

        await foreach (LiveEvent _ in client.StreamAsync(OtherRider, "2026-11-30T18:04:12.4120000Z", TestContext.Current.CancellationToken)) { }

        HttpRequestMessage request = Assert.Single(handler.Requests);
        Assert.Equal($"https://api.example.test/api/statistics/riders/{OtherRider}/live", request.RequestUri.ToString());
        Assert.Equal("Bearer token-1", request.Headers.Authorization.ToString());
        Assert.Equal("text/event-stream", Assert.Single(request.Headers.Accept).MediaType);
        Assert.Equal("2026-11-30T18:04:12.4120000Z", Assert.Single(request.Headers.GetValues("Last-Event-ID")));
    }

    [Fact]
    public async Task Stream_RefusedThrowsWithStatus()
    {
        (LiveFeedClient client, QueueHandler handler, _) = Client();
        handler.Then(Status(HttpStatusCode.TooManyRequests));

        LiveFeedException e = await Assert.ThrowsAsync<LiveFeedException>(async () =>
        {
            await foreach (LiveEvent _ in client.StreamAsync(null, null, TestContext.Current.CancellationToken)) { }
        });

        Assert.Equal(HttpStatusCode.TooManyRequests, e.StatusCode);
    }

    [Fact]
    public async Task Snapshot_NoContentIsNull()
    {
        (LiveFeedClient client, QueueHandler handler, _) = Client();
        handler.Then(Status(HttpStatusCode.NoContent));

        Assert.Null(await client.GetSnapshotAsync(null, null, TestContext.Current.CancellationToken));
        Assert.Equal("https://api.example.test/api/statistics/me/live/session", handler.Requests[0].RequestUri.ToString());
    }

    [Fact]
    public async Task Snapshot_ReadsSessionAndRowsSince()
    {
        (LiveFeedClient client, QueueHandler handler, _) = Client();
        LiveSnapshot sent = new(Summary(), PursuitSamples(0, 9, 12), [Entry(1, 0, 17.9)], T0.AddSeconds(17.9));
        handler.Then(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(sent, Json)) });

        LiveSnapshot snapshot = await client.GetSnapshotAsync(Rider, T0, TestContext.Current.CancellationToken);

        Assert.Equal(sent.Samples, snapshot.Samples);
        Assert.Equal(sent.Entries, snapshot.Entries);
        Assert.Equal(sent.Latest, snapshot.Latest);
        Assert.Equal($"/api/statistics/riders/{Rider}/live/session?since=2026-11-30T18%3A00%3A00.0000000Z", handler.Requests[0].RequestUri.PathAndQuery);
    }

    [Fact]
    public async Task CoachedRiders()
    {
        (LiveFeedClient client, QueueHandler handler, _) = Client();
        handler.Then(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("""[{"userId":"8ebd0000-0000-0000-0000-000000000002","profileName":"Kari","isPublic":true}]"""),
        });

        CoachedRider rider = Assert.Single(await client.GetCoachedRidersAsync(TestContext.Current.CancellationToken));

        Assert.Equal(new CoachedRider(OtherRider, "Kari", true), rider);
        Assert.Equal("/api/statistics/me/coached-riders", handler.Requests[0].RequestUri.PathAndQuery);
    }
}

public class LiveFeedTests
{
    private static (LiveFeed, QueueHandler, FixedTokens, FakeTimeProvider) Feed()
    {
        QueueHandler handler = new();
        FixedTokens tokens = new();
        HttpClient http = new(handler) { BaseAddress = new Uri("https://api.example.test/api/statistics/") };
        FakeTimeProvider time = new(T0);
        return (new LiveFeed(new LiveFeedClient(http, tokens), time), handler, tokens, time);
    }

    /// <summary>Runs the feed, moving the fake clock along whenever it waits, until it stops.</summary>
    private static async Task<LiveFeedStatus> Run(LiveFeed feed, FakeTimeProvider time, LiveSessionTracker tracker, List<TimeSpan> waits = null)
    {
        DateTimeOffset reconnecting = default;
        feed.StatusChanged += (_, status) =>
        {
            if (status == LiveFeedStatus.Reconnecting) reconnecting = time.GetUtcNow();
            if (status == LiveFeedStatus.Connecting && reconnecting != default) waits?.Add(time.GetUtcNow() - reconnecting);
        };
        Task<LiveFeedStatus> run = feed.RunAsync(tracker, TestContext.Current.CancellationToken);

        for (int i = 0; i < 1000 && !run.IsCompleted; i++)
        {
            await Task.Delay(1, TestContext.Current.CancellationToken);
            time.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.True(run.IsCompleted, "The feed did not stop.");
        return await run;
    }

    [Fact]
    public async Task Forbidden_Stops()
    {
        (LiveFeed feed, QueueHandler handler, _, FakeTimeProvider time) = Feed();

        LiveFeedStatus status = await Run(feed, time, new LiveSessionTracker(OtherRider));

        Assert.Equal(LiveFeedStatus.NotAllowed, status);
        Assert.Equal(LiveFeedStatus.NotAllowed, feed.Status);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Unauthorized_RetriesOnceWithNewToken()
    {
        (LiveFeed feed, QueueHandler handler, FixedTokens tokens, FakeTimeProvider time) = Feed();
        handler.WhenEmpty = HttpStatusCode.Unauthorized;

        LiveFeedStatus status = await Run(feed, time, new LiveSessionTracker());

        Assert.Equal(LiveFeedStatus.SignInNeeded, status);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(2, tokens.Calls);
    }

    [Fact]
    public async Task Failures_BackOff()
    {
        (LiveFeed feed, QueueHandler handler, _, FakeTimeProvider time) = Feed();
        handler
            .Then(Status(HttpStatusCode.ServiceUnavailable))
            .Then(() => throw new HttpRequestException("offline"))
            .Then(Status(HttpStatusCode.TooManyRequests))
            .Then(Status(HttpStatusCode.BadGateway))
            .Then(Status(HttpStatusCode.InternalServerError));
        List<TimeSpan> waits = [];

        await Run(feed, time, new LiveSessionTracker(), waits);

        Assert.Equal(6, handler.Requests.Count);
        Assert.Equal([1, 2, 5, 10, 10], waits.Select(x => x.TotalSeconds));
    }

    [Fact]
    public async Task StreamEnd_ReconnectsFreshAndRebuilds()
    {
        (LiveFeed feed, QueueHandler handler, _, FakeTimeProvider time) = Feed();
        List<LiveSample> samples = PursuitSamples(0, 9, 12, 17.5);
        handler
            .Then(Stream(SessionEvent(Summary()), SampleEvent(samples[0]), SampleEvent(samples[1])))
            // While disconnected, a late passing removed the second sample; the new connection sends the whole session.
            .Then(Stream(SessionEvent(Summary()), SampleEvent(samples[0]), SampleEvent(samples[2])));
        LiveSessionTracker tracker = new();
        List<bool> changes = [];
        List<LiveFeedStatus> statuses = [];
        feed.SessionChanged += (_, newSession) => changes.Add(newSession);
        feed.StatusChanged += (_, status) => statuses.Add(status);
        List<TimeSpan> waits = [];

        await Run(feed, time, tracker, waits);

        Assert.Equal([samples[0].Id, samples[2].Id], tracker.Samples.Select(x => x.Id).Order());
        Assert.DoesNotContain(true, changes);
        Assert.Equal(3, handler.Requests.Count);
        Assert.All(handler.Requests, x => Assert.False(x.Headers.Contains("Last-Event-ID")));
        Assert.Equal(TimeSpan.FromSeconds(3), waits[0]);
        Assert.Equal(
            [LiveFeedStatus.Connecting, LiveFeedStatus.Connected, LiveFeedStatus.Reconnecting,
             LiveFeedStatus.Connecting, LiveFeedStatus.Connected, LiveFeedStatus.Reconnecting,
             LiveFeedStatus.Connecting, LiveFeedStatus.NotAllowed],
            statuses);
    }

    [Fact]
    public async Task NewSessionAfterReconnect_IsReportedAsNew()
    {
        (LiveFeed feed, QueueHandler handler, _, FakeTimeProvider time) = Feed();
        handler
            .Then(Stream(SessionEvent(Summary()), SampleEvent(PursuitSamples(0, 9)[0])))
            .Then(Stream(SessionEvent(Summary(NextSessionId))));
        LiveSessionTracker tracker = new();
        List<bool> changes = [];
        feed.SessionChanged += (_, newSession) => changes.Add(newSession);

        await Run(feed, time, tracker);

        Assert.Equal([false, false, true], changes);
        Assert.Equal(NextSessionId, tracker.Session.Id);
    }

    [Fact]
    public async Task SilentStream_IsDropped()
    {
        (LiveFeed feed, QueueHandler handler, _, FakeTimeProvider time) = Feed();
        handler.Then(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HangingStream()) });

        LiveFeedStatus status = await Run(feed, time, new LiveSessionTracker());

        Assert.Equal(LiveFeedStatus.NotAllowed, status);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Cancel_Stops()
    {
        (LiveFeed feed, QueueHandler handler, _, _) = Feed();
        handler.Then(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(new HangingStream()) });
        using CancellationTokenSource cancel = new();

        Task<LiveFeedStatus> run = feed.RunAsync(new LiveSessionTracker(), cancel.Token);
        await Task.Delay(20, TestContext.Current.CancellationToken);
        cancel.Cancel();

        Assert.Equal(LiveFeedStatus.Stopped, await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken));
    }

    /// <summary>A response body that never sends anything until cancelled.</summary>
    private sealed class HangingStream : System.IO.Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, System.IO.SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();
    }
}
