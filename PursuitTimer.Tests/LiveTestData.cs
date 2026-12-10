using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using PursuitTimer.Live;

namespace PursuitTimer.Tests;

/// <summary>
/// Builders for live API rows and recorded streams, in the server's JSON shapes.
/// </summary>
internal static class LiveTestData
{
    public static readonly Guid Rider = Guid.Parse("8ebd0000-0000-0000-0000-000000000001");
    public static readonly Guid OtherRider = Guid.Parse("8ebd0000-0000-0000-0000-000000000002");
    public static readonly Guid SessionId = Guid.Parse("1a2b0000-0000-0000-0000-000000000001");
    public static readonly Guid NextSessionId = Guid.Parse("1a2b0000-0000-0000-0000-000000000002");

    /// <summary>The green and red pursuit lines, and a 200 m start loop between them.</summary>
    public static readonly Guid Green = Guid.Parse("77aa0000-0000-0000-0000-00000000000a");
    public static readonly Guid Red = Guid.Parse("77aa0000-0000-0000-0000-00000000000b");
    public static readonly Guid Start200 = Guid.Parse("77aa0000-0000-0000-0000-00000000000c");

    public static readonly Guid Lap250 = Guid.Parse("99990000-0000-0000-0000-000000000250");

    public static readonly DateTimeOffset T0 = new(2026, 11, 30, 18, 0, 0, TimeSpan.Zero);

    public static LiveSessionSummary Summary(Guid? id = null) => new(
        id ?? SessionId, Guid.Empty, T0, T0.AddMinutes(10), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(9),
        5000, 11.5, 15.1, 3, [new LiveSessionItem(Lap250, "250 m")]);

    public static LiveSample Sample(int n, Guid from, Guid to, double startSeconds, double endSeconds, Guid? rider = null, Guid? session = null) => new(
        Guid.Parse($"5a5a0000-0000-0000-0000-{n:D12}"), rider ?? Rider, session ?? SessionId, from, to,
        T0.AddSeconds(startSeconds), T0.AddSeconds(endSeconds), T0.AddSeconds(endSeconds) - T0.AddSeconds(startSeconds),
        62.5, 62.5 / (endSeconds - startSeconds), 250);

    public static LiveEntry Entry(int n, double startSeconds, double endSeconds, Guid? item = null) => new(
        Guid.Parse($"e0e00000-0000-0000-0000-{n:D12}"), Rider, SessionId, item ?? Lap250, "250 m", 250,
        T0.AddSeconds(startSeconds), T0.AddSeconds(endSeconds), T0.AddSeconds(endSeconds) - T0.AddSeconds(startSeconds),
        250 / (endSeconds - startSeconds), 250, true);

    /// <summary>
    /// Half laps of 125 m between the pursuit lines, with the 200 m loop passed on the way from red
    /// to green: green, red, 200 m start, green, red, ... The times are cumulative seconds.
    /// </summary>
    public static List<LiveSample> PursuitSamples(params double[] passings)
    {
        Guid[] points = [Green, Red, Start200];
        List<LiveSample> samples = [];
        for (int i = 1; i < passings.Length; i++)
        {
            samples.Add(Sample(i, points[(i - 1) % 3], points[i % 3], passings[i - 1], passings[i]));
        }
        return samples;
    }

    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static string SseEvent(string type, object data, string id = null)
    {
        StringBuilder text = new();
        text.Append("event: ").Append(type).Append('\n');
        if (id is not null) text.Append("id: ").Append(id).Append('\n');
        text.Append("data: ").Append(JsonSerializer.Serialize(data, Json)).Append("\n\n");
        return text.ToString();
    }

    public static string SessionEvent(LiveSessionSummary session, Guid? rider = null) =>
        SseEvent("session", new { riderId = rider ?? Rider, session });

    public static string SampleEvent(LiveSample sample) => SseEvent("sample", sample, sample.TimeEnd.UtcDateTime.ToString("O"));

    public static string EntryEvent(LiveEntry entry) => SseEvent("entry", entry, entry.TimeEnd.UtcDateTime.ToString("O"));

    public static string RevisedEvent(IEnumerable<Guid> samples, IEnumerable<Guid> entries = null) =>
        SseEvent("revised", new { riderId = Rider, removedSampleIds = samples, removedEntryIds = entries ?? [] });

    public static HttpResponseMessage Stream(params string[] events) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(string.Concat(events), Encoding.UTF8, "text/event-stream"),
    };

    public static HttpResponseMessage Status(HttpStatusCode status) => new(status);
}

/// <summary>Answers requests with queued responses and records the requests.</summary>
internal sealed class QueueHandler : HttpMessageHandler
{
    private readonly Queue<Func<HttpResponseMessage>> _responses = new();

    public List<HttpRequestMessage> Requests { get; } = [];

    /// <summary>Request bodies, read when sent, since the caller disposes the content.</summary>
    public List<string> Bodies { get; } = [];

    /// <summary>Answered once the queue is empty.</summary>
    public HttpStatusCode WhenEmpty { get; set; } = HttpStatusCode.Forbidden;

    public QueueHandler Then(HttpResponseMessage response)
    {
        _responses.Enqueue(() => response);
        return this;
    }

    public QueueHandler Then(Func<HttpResponseMessage> response)
    {
        _responses.Enqueue(response);
        return this;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        Bodies.Add(request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken));
        return _responses.Count > 0 ? _responses.Dequeue()() : new HttpResponseMessage(WhenEmpty);
    }
}

internal sealed class FixedTokens : IAccessTokenProvider
{
    public int Calls { get; private set; }

    public ValueTask<string> GetAccessTokenAsync(CancellationToken cancellationToken)
    {
        Calls++;
        return ValueTask.FromResult($"token-{Calls}");
    }
}
