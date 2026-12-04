using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Time.Testing;
using PursuitTimer.Live;
using static PursuitTimer.Tests.LiveTestData;

namespace PursuitTimer.Tests;

public class LiveSettingsTests
{
    [Fact]
    public void Default_IsOffForMeWithLapsAtTheGreenLine()
    {
        LiveSettings settings = new LiveSettingsStore(new MemoryStore()).Get();

        Assert.Equal(LiveSettings.Default, settings);
    }

    [Fact]
    public void Saved_IsReadBack()
    {
        LiveSettingsStore store = new(new MemoryStore());
        LiveSettings saved = new(true, OtherRider, "Kari", LiveSplitChoice.RedLine);

        store.Save(saved);

        Assert.Equal(saved, store.Get());
    }

    [Fact]
    public void BackToMe_ForgetsTheRiderName()
    {
        LiveSettingsStore store = new(new MemoryStore());
        store.Save(new LiveSettings(true, OtherRider, "Kari", LiveSplitChoice.RedLine));

        store.Save(new LiveSettings(true, null, "Kari", LiveSplitChoice.RedLine));

        Assert.Equal(new LiveSettings(true, null, null, LiveSplitChoice.RedLine), store.Get());
    }

    [Fact]
    public void UnknownChoice_FallsBackToTheGreenLine()
    {
        MemoryStore memory = new();
        memory.Set(LiveSettingsStore.KeySplits, "Sideways");

        Assert.Equal(LiveSplitChoice.GreenLine, new LiveSettingsStore(memory).Get().Splits);
    }

    [Theory]
    [InlineData("Green line", true, false)]
    [InlineData("Pursuit GREEN", true, false)]
    [InlineData("Grønn", true, false)]
    [InlineData("Grønt", true, false)]
    [InlineData("Red line", false, true)]
    [InlineData("Rød linje", false, true)]
    [InlineData("Rødt", false, true)]
    [InlineData("Finish", false, false)]
    [InlineData("200m start", false, false)]
    [InlineData("Redbull", false, false)]
    [InlineData("Greenhouse", false, false)]
    [InlineData(null, false, false)]
    public void LineColours_AreReadFromNames(string name, bool green, bool red)
    {
        Assert.Equal(green, LiveSplitPoints.IsGreen(name));
        Assert.Equal(red, LiveSplitPoints.IsRed(name));
    }

    private static readonly Dictionary<Guid, string> Names = new()
    {
        [Green] = "Green line",
        [Red] = "Red line",
        [Start200] = "200m start",
    };

    [Fact]
    public void GreenLine_IsTheGreenPoint()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Green }), LiveSplitPoints.Resolve(LiveSplitChoice.GreenLine, Names));
    }

    [Fact]
    public void RedLine_IsTheRedPoint()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Red }), LiveSplitPoints.Resolve(LiveSplitChoice.RedLine, Names));
    }

    [Fact]
    public void WithoutColouredNames_TheFirstPointPassedIsUsed()
    {
        Assert.Equal(LiveSplitSource.Points.FirstPassed, LiveSplitPoints.Resolve(LiveSplitChoice.GreenLine, new Dictionary<Guid, string> { [Start200] = "200m start" }));
    }
}

public class CoursePointNamesTests
{
    private static HttpResponseMessage Point(Guid id, string name) => new(HttpStatusCode.OK)
    {
        Content = new StringContent($$"""{"id":"{{id}}","name":"{{name}}","timingPointId":null}"""),
    };

    [Fact]
    public async Task Names_AreReadOnceEach()
    {
        QueueHandler handler = new();
        handler.Then(Point(Green, "Green line")).Then(Point(Red, "Red line"));
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        await names.GetAsync([Green, Red, Green], TestContext.Current.CancellationToken);
        IReadOnlyDictionary<Guid, string> again = await names.GetAsync([Red, Green], TestContext.Current.CancellationToken);

        Assert.Equal("Green line", again[Green]);
        Assert.Equal("Red line", again[Red]);
        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal($"/api/facilities/coursepoint/{Green}", handler.Requests[0].RequestUri.PathAndQuery);
    }

    [Fact]
    public async Task FailedName_IsTriedAgain()
    {
        QueueHandler handler = new();
        handler.Then(Status(HttpStatusCode.ServiceUnavailable)).Then(Point(Green, "Green line"));
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        Assert.Empty(await names.GetAsync([Green], TestContext.Current.CancellationToken));
        Assert.Equal("Green line", (await names.GetAsync([Green], TestContext.Current.CancellationToken))[Green]);
    }
}

public class LiveTimingTests
{
    private static HttpResponseMessage Named(Guid id, string name) =>
        new(HttpStatusCode.OK) { Content = new StringContent($$"""{"id":"{{id}}","name":"{{name}}"}""") };

    private static HttpResponseMessage Snapshot(double latestSeconds) => new(HttpStatusCode.OK)
    {
        Content = new StringContent(System.Text.Json.JsonSerializer.Serialize(
            new LiveSnapshot(Summary(), [], [], T0.AddSeconds(latestSeconds)), Json)),
    };

    private static LiveTiming Live(QueueHandler api)
    {
        QueueHandler facilities = new();
        facilities.Then(() => Named(Green, "Grønn")).Then(() => Named(Red, "Rød")).Then(() => Named(Start200, "200 m"));
        facilities.WhenEmpty = HttpStatusCode.NotFound;

        return new(
            new LiveFeedClient(new HttpClient(api) { BaseAddress = new Uri("https://api.example.test/api/statistics/") }, new FixedTokens()),
            new CoursePointNames(new HttpClient(facilities) { BaseAddress = new Uri("https://api.example.test/api/facilities/") }),
            new FakeTimeProvider(T0));
    }

    /// <summary>Runs until an update matches, then stops; returns every update.</summary>
    private static async Task<List<LiveTimingUpdate>> RunUntil(LiveTiming live, Func<LiveTimingUpdate, bool> done, bool resume = false)
    {
        List<LiveTimingUpdate> updates = [];
        TaskCompletionSource seen = new();
        live.Updated += (_, update) =>
        {
            lock (updates) updates.Add(update);
            if (done(update)) seen.TrySetResult();
        };
        using CancellationTokenSource cancel = new();

        Task<LiveFeedStatus> run = live.RunAsync(new LiveSettings(true, null, null, LiveSplitChoice.GreenLine), () => new TimingTarget(), resume, cancel.Token);
        await seen.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        cancel.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        lock (updates) return [.. updates];
    }

    [Fact]
    public async Task GreenLine_GivesLapsAndRedShowsTheTimeSinceGreen()
    {
        QueueHandler api = new();
        api.Then(Status(HttpStatusCode.NoContent))
            .Then(Stream([SessionEvent(Summary()), .. PursuitSamples(0, 9, 12, 17.5, 26.6).Select(SampleEvent)]));

        List<LiveTimingUpdate> updates = await RunUntil(Live(api), x => x.Intermediate?.CoursePointId == Red && x.Session.Splits.Count == 1);

        // green 0, red 9, 200 m 12, green 17.5, red 26.6: one lap, then red 9.1 s into the next.
        LiveTimingUpdate last = updates.Last(x => x.Intermediate?.CoursePointId == Red && x.Session.Splits.Count == 1);
        Assert.Equal(17.5, Math.Round(Assert.Single(last.Session.Splits).Split.TotalSeconds, 3));
        Assert.Equal(9.1, Math.Round(last.Intermediate.SinceLap.TotalSeconds, 3));
        Assert.Equal(T0.UtcDateTime.AddSeconds(26.6), last.Intermediate.Time);
        Assert.DoesNotContain(updates, x => x.NewSession);
        Assert.EndsWith("/me/live/session", api.Requests[0].RequestUri.AbsolutePath);
    }

    [Fact]
    public async Task Starting_DoesNotReplayEarlierPassings()
    {
        QueueHandler api = new();
        api.Then(Snapshot(12))
            .Then(Stream([SessionEvent(Summary()), .. PursuitSamples(0, 9, 12, 17.5, 26.6, 30, 35.2).Select(SampleEvent)]));

        List<LiveTimingUpdate> updates = await RunUntil(Live(api), x => x.Session.Splits.Count == 1 && x.Intermediate is null);

        // Up to 12 s happened before live timing started: the session starts at green 17.5.
        LiveTimingUpdate last = updates.Last(x => x.Session.Splits.Count == 1);
        Assert.Equal(T0.UtcDateTime.AddSeconds(17.5), last.Session.StartTime);
        Assert.Equal(17.7, Math.Round(Assert.Single(last.Session.Splits).Split.TotalSeconds, 3));
        Assert.DoesNotContain(updates, x => x.Session.Splits.Count > 1);
    }

    [Fact]
    public async Task Resuming_KeepsTheStart()
    {
        QueueHandler api = new();
        LiveTiming live = Live(api);
        api.Then(Snapshot(12)).Then(Stream([SessionEvent(Summary()), .. PursuitSamples(0, 9, 12, 17.5).Select(SampleEvent)]));
        await RunUntil(live, x => x.Session.IsRunning);

        // Back from the background: no new snapshot, and the start at 12 s still counts.
        api.Then(Stream([SessionEvent(Summary()), .. PursuitSamples(0, 9, 12, 17.5, 26.6, 30, 35.2).Select(SampleEvent)]));
        List<LiveTimingUpdate> updates = await RunUntil(live, x => x.Session.Splits.Count == 1 && x.Intermediate is null, resume: true);

        Assert.Equal(17.7, Math.Round(updates.Last().Session.Splits[0].Split.TotalSeconds, 3));
        Assert.Equal(3, api.Requests.Count);
    }
}
