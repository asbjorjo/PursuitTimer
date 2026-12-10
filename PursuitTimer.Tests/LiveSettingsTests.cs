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
        LiveSettings saved = new(true, OtherRider, "Kari", Red, new HashSet<Guid> { Start200, Green });

        store.Save(saved);

        Assert.Equal(saved, store.Get());
    }

    [Fact]
    public void BackToMe_ForgetsTheRiderName()
    {
        LiveSettingsStore store = new(new MemoryStore());
        store.Save(new LiveSettings(true, OtherRider, "Kari", Red, null));

        store.Save(new LiveSettings(true, null, "Kari", Red, null));

        Assert.Equal(new LiveSettings(true, null, null, Red, null), store.Get());
    }

    [Fact]
    public void BrokenValues_AreLeftOut()
    {
        MemoryStore memory = new();
        memory.Set(LiveSettingsStore.KeyLapPoint, "Sideways");
        memory.Set(LiveSettingsStore.KeyHiddenPoints, $"x,{Red},");

        LiveSettings settings = new LiveSettingsStore(memory).Get();

        Assert.Null(settings.LapPoint);
        Assert.Equal([Red], settings.HiddenPoints);
    }

    [Fact]
    public void Track_IsReadBack()
    {
        LiveSettingsStore store = new(new MemoryStore());
        Assert.Null(store.GetTrack());

        store.SaveTrack(new LiveTrack(Lap250, [new LiveTrackPoint(Green, "Green line"), new LiveTrackPoint(Red, "Red line")]));

        LiveTrack track = store.GetTrack();
        Assert.Equal(Lap250, track.FacilityId);
        Assert.Equal(["Green line", "Red line"], track.Points.Select(x => x.Name));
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

    private static LiveSettings Choosing(Guid? lap, params Guid[] hidden) => new(true, null, null, lap, hidden.ToHashSet());

    [Fact]
    public void ByDefault_TheGreenLineGivesLaps()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Green }), LiveSplitPoints.Resolve(Choosing(null), Names));
    }

    [Fact]
    public void ChosenPoint_GivesLapsAndHiddenPointsCarryOver()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Start200 }, new HashSet<Guid> { Green }),
            LiveSplitPoints.Resolve(Choosing(Start200, Green), Names));
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Red }), LiveSplitPoints.Resolve(Choosing(Red), new Dictionary<Guid, string>()));
    }

    [Fact]
    public void ChosenPointOfAnotherTrack_FallsBackToTheGreenLine()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Green }), LiveSplitPoints.Resolve(Choosing(Lap250), Names));
    }

    [Fact]
    public void WithoutColouredNames_TheFirstPointPassedIsUsed()
    {
        Assert.Equal(LiveSplitSource.Points.FirstPassed, LiveSplitPoints.Resolve(Choosing(null), new Dictionary<Guid, string> { [Start200] = "200m start" }));
    }
}

public class CoursePointNamesTests
{
    [Fact]
    public async Task Facilities_AreListedByName()
    {
        QueueHandler handler = new();
        handler.Then(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""[{"id":"{{Lap250}}","name":"Sola Arena","timeZone":"Europe/Oslo","layouts":[]},{"id":"{{Green}}","name":"Asker","layouts":[]}]"""),
        });
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        IReadOnlyList<LiveFacility> facilities = await names.GetFacilitiesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("/api/facilities/facility", handler.Requests[0].RequestUri.PathAndQuery);
        Assert.Equal([new LiveFacility(Green, "Asker"), new LiveFacility(Lap250, "Sola Arena")], facilities);
    }

    [Fact]
    public async Task Facilities_FailureSaysWhatWentWrong()
    {
        QueueHandler handler = new() { WhenEmpty = HttpStatusCode.ServiceUnavailable };
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        LiveFetchException e = await Assert.ThrowsAsync<LiveFetchException>(() => names.GetFacilitiesAsync(TestContext.Current.CancellationToken));

        Assert.Equal("HTTP 503 ServiceUnavailable, https://api.example.test/api/facilities/facility", e.Message);
    }

    [Fact]
    public async Task Facilities_UnexpectedAnswerSaysWhat()
    {
        QueueHandler handler = new();
        handler.Then(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"items":[]}""") });
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        LiveFetchException e = await Assert.ThrowsAsync<LiveFetchException>(() => names.GetFacilitiesAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("JsonException: ", e.Message);
    }

    [Fact]
    public async Task Facilities_SlowAnswerSaysSo()
    {
        QueueHandler handler = new();
        handler.Then(() => throw new TaskCanceledException("timed out"));
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        LiveFetchException e = await Assert.ThrowsAsync<LiveFetchException>(() => names.GetFacilitiesAsync(TestContext.Current.CancellationToken));

        Assert.StartsWith("No answer in time", e.Message);
    }

    [Fact]
    public async Task Refused_IsTriedAgainWithTheRidersToken()
    {
        QueueHandler handler = new();
        handler.Then(Status(HttpStatusCode.Unauthorized)).Then(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($$"""[{"id":"{{Lap250}}","name":"Sola Arena"}]"""),
        });
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") }, new FixedTokens());

        IReadOnlyList<LiveFacility> facilities = await names.GetFacilitiesAsync(TestContext.Current.CancellationToken);

        Assert.Equal("Sola Arena", Assert.Single(facilities).Name);
        Assert.Null(handler.Requests[0].Headers.Authorization);
        Assert.Equal("Bearer token-1", handler.Requests[1].Headers.Authorization.ToString());
    }

    [Fact]
    public async Task Track_ListsLayoutPointsInOrder()
    {
        QueueHandler handler = new();
        handler.Then(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent($$$"""
                [
                  {"id":"{{{Guid.NewGuid()}}}","facilityId":"{{{Lap250}}}","inUse":false,"segments":[
                    {"order":0,"start":{"id":"{{{OtherRider}}}","name":"Old"},"end":{"id":"{{{Green}}}","name":"Green line"}}]},
                  {"id":"{{{Guid.NewGuid()}}}","facilityId":"{{{Lap250}}}","inUse":true,"segments":[
                    {"order":1,"start":{"id":"{{{Red}}}","name":"Red line"},"end":{"id":"{{{Start200}}}","name":"200m start"}},
                    {"order":0,"start":{"id":"{{{Green}}}","name":"Green line"},"end":{"id":"{{{Red}}}","name":"Red line"}},
                    {"order":2,"start":{"id":"{{{Start200}}}","name":"200m start"},"end":{"id":"{{{Green}}}","name":"Green line"}}]}
                ]
                """),
        });
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        LiveTrack track = await names.GetTrackAsync(Lap250, TestContext.Current.CancellationToken);

        Assert.Equal($"/api/facilities/facility/{Lap250}/layouts", handler.Requests[0].RequestUri.PathAndQuery);
        Assert.Equal([Green, Red, Start200, OtherRider], track.Points.Select(x => x.Id));
        // The names are known from the layout, without asking for each point.
        Assert.Equal("Red line", (await names.GetAsync([Red], TestContext.Current.CancellationToken))[Red]);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Track_NullWhenItCantBeRead()
    {
        QueueHandler handler = new() { WhenEmpty = HttpStatusCode.ServiceUnavailable };
        CoursePointNames names = new(new HttpClient(handler) { BaseAddress = new Uri("https://api.example.test/api/facilities/") });

        Assert.Null(await names.GetTrackAsync(Lap250, TestContext.Current.CancellationToken));
        Assert.StartsWith("HTTP 503", names.LastTrackFailure);
    }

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
    private static async Task<List<LiveTimingUpdate>> RunUntil(LiveTiming live, Func<LiveTimingUpdate, bool> done, bool resume = false, LiveSettings settings = null)
    {
        List<LiveTimingUpdate> updates = [];
        TaskCompletionSource seen = new();
        live.Updated += (_, update) =>
        {
            lock (updates) updates.Add(update);
            if (done(update)) seen.TrySetResult();
        };
        using CancellationTokenSource cancel = new();

        Task<LiveFeedStatus> run = live.RunAsync(settings ?? new LiveSettings(true, null, null, null, null), () => new TimingTarget(), resume, cancel.Token);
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

    private sealed class PathHandler(Dictionary<string, string> bodies) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(bodies.TryGetValue(request.RequestUri.AbsolutePath, out string body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    [Fact]
    public async Task ChosenLapPoint_FromTheTrackLayout()
    {
        QueueHandler api = new();
        LiveSessionSummary session = Summary() with { FacilityId = Lap250 };
        api.Then(Status(HttpStatusCode.NoContent))
            .Then(Stream([SessionEvent(session), .. PursuitSamples(0, 9, 12, 17.5, 26.6, 30, 35.2).Select(SampleEvent)]));
        PathHandler facilities = new(new()
        {
            [$"/api/facilities/facility/{Lap250}/layouts"] = $$$"""
                [{"inUse":true,"segments":[
                  {"order":0,"start":{"id":"{{{Green}}}","name":"Green line"},"end":{"id":"{{{Red}}}","name":"Red line"}},
                  {"order":1,"start":{"id":"{{{Red}}}","name":"Red line"},"end":{"id":"{{{Start200}}}","name":"200 m"}}]}]
                """,
        });
        LiveTiming live = new(
            new LiveFeedClient(new HttpClient(api) { BaseAddress = new Uri("https://api.example.test/api/statistics/") }, new FixedTokens()),
            new CoursePointNames(new HttpClient(facilities) { BaseAddress = new Uri("https://api.example.test/api/facilities/") }),
            new FakeTimeProvider(T0));
        LiveTrack found = null;
        live.TrackFound += (_, track) => found = track;

        // Laps at the red line; the 200 m start is hidden.
        List<LiveTimingUpdate> updates = await RunUntil(live, x => x.Intermediate?.CoursePointId == Green && found is not null,
            settings: new LiveSettings(true, null, null, Red, new HashSet<Guid> { Start200 }));

        LiveTimingUpdate last = updates.Last();
        Assert.Equal(17.6, Math.Round(Assert.Single(last.Session.Splits).Split.TotalSeconds, 3));
        Assert.Equal(8.6, Math.Round(last.Intermediate.SinceLap.TotalSeconds, 3));
        Assert.Equal([Green, Red, Start200], found.Points.Select(x => x.Id));
        Assert.Equal(Lap250, found.FacilityId);
    }
}
