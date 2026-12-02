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
    public void Default_IsOffForMeWithPursuitLines()
    {
        LiveSettings settings = new LiveSettingsStore(new MemoryStore()).Get();

        Assert.Equal(LiveSettings.Default, settings);
    }

    [Fact]
    public void Saved_IsReadBack()
    {
        LiveSettingsStore store = new(new MemoryStore());
        LiveSettings saved = new(true, OtherRider, "Kari", LiveSplitChoice.GreenLineLaps);

        store.Save(saved);

        Assert.Equal(saved, store.Get());
    }

    [Fact]
    public void BackToMe_ForgetsTheRiderName()
    {
        LiveSettingsStore store = new(new MemoryStore());
        store.Save(new LiveSettings(true, OtherRider, "Kari", LiveSplitChoice.EveryPoint));

        store.Save(new LiveSettings(true, null, "Kari", LiveSplitChoice.EveryPoint));

        Assert.Equal(new LiveSettings(true, null, null, LiveSplitChoice.EveryPoint), store.Get());
    }

    [Fact]
    public void UnknownChoice_FallsBackToPursuitLines()
    {
        MemoryStore memory = new();
        memory.Set(LiveSettingsStore.KeySplits, "Sideways");

        Assert.Equal(LiveSplitChoice.PursuitLines, new LiveSettingsStore(memory).Get().Splits);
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
    public void PursuitLines_AreGreenAndRed()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Green, Red }), LiveSplitPoints.Resolve(LiveSplitChoice.PursuitLines, Names));
    }

    [Fact]
    public void GreenLineLaps_AreGreenOnly()
    {
        Assert.Equal(new LiveSplitSource.Points(new HashSet<Guid> { Green }), LiveSplitPoints.Resolve(LiveSplitChoice.GreenLineLaps, Names));
    }

    [Fact]
    public void WithoutColouredNames_EveryPointIsUsed()
    {
        Assert.Equal(LiveSplitSource.EveryPoint, LiveSplitPoints.Resolve(LiveSplitChoice.PursuitLines, new Dictionary<Guid, string> { [Start200] = "200m start" }));
        Assert.Equal(LiveSplitSource.EveryPoint, LiveSplitPoints.Resolve(LiveSplitChoice.EveryPoint, Names));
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
    [Fact]
    public async Task PursuitSession_ShowsHalfLapsOnceLinesAreNamed()
    {
        QueueHandler api = new();
        api.Then(Stream([SessionEvent(Summary()), .. PursuitSamples(0, 9, 12, 17.5, 26.6).Select(SampleEvent)]));
        QueueHandler facilities = new();
        facilities
            .Then(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"id":"{{Green}}","name":"Grønn"}""") })
            .Then(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"id":"{{Red}}","name":"Rød"}""") })
            .Then(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent($$"""{"id":"{{Start200}}","name":"200 m"}""") });
        facilities.WhenEmpty = HttpStatusCode.NotFound;

        LiveTiming live = new(
            new LiveFeedClient(new HttpClient(api) { BaseAddress = new Uri("https://api.example.test/api/statistics/") }, new FixedTokens()),
            new CoursePointNames(new HttpClient(facilities) { BaseAddress = new Uri("https://api.example.test/api/facilities/") }),
            new FakeTimeProvider(T0));
        List<LiveTimingUpdate> updates = [];
        TaskCompletionSource named = new();
        live.Updated += (_, update) =>
        {
            lock (updates) updates.Add(update);
            if (update.Session.Splits.Count == 3) named.TrySetResult();
        };
        using CancellationTokenSource cancel = new();

        Task<LiveFeedStatus> run = live.RunAsync(new LiveSettings(true, null, null, LiveSplitChoice.PursuitLines), () => new TimingTarget(), cancel.Token);
        await named.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        cancel.Cancel();
        await run.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        LiveTimingUpdate last;
        lock (updates) last = updates.Last(x => x.Session.Splits.Count == 3);
        // Half laps: green 0, red 9, green 17.5, red 26.6.
        Assert.Equal([9, 8.5, 9.1], last.Session.Splits.Select(x => Math.Round(x.Split.TotalSeconds, 3)));
        Assert.DoesNotContain(updates, x => x.NewSession);
    }
}
