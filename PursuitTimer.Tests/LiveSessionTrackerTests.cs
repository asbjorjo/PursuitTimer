using PursuitTimer.Live;
using static PursuitTimer.Tests.LiveTestData;

namespace PursuitTimer.Tests;

public class LiveSessionTrackerTests
{
    private static readonly LiveSplitSource PursuitLines = new LiveSplitSource.Points(new HashSet<Guid> { Green, Red });
    private static readonly LiveSplitSource GreenLine = new LiveSplitSource.Points(new HashSet<Guid> { Green });
    private static readonly LiveSplitSource AllPoints = new LiveSplitSource.Points(new HashSet<Guid> { Green, Red, Start200 });

    private static LiveSessionTracker Tracking(IEnumerable<LiveSample> samples, IEnumerable<LiveEntry> entries = null)
    {
        LiveSessionTracker tracker = new();
        tracker.Apply(new LiveSessionChanged(Rider, Summary()), out _);
        foreach (LiveSample sample in samples) tracker.Apply(new LiveSampleReceived(sample), out _);
        foreach (LiveEntry entry in entries ?? []) tracker.Apply(new LiveEntryReceived(entry), out _);
        return tracker;
    }

    private static double[] Seconds(TimingSession session) =>
        session.Splits.Select(x => Math.Round(x.Split.TotalSeconds, 3)).ToArray();

    [Fact]
    public void PursuitLines_GiveHalfLapSplits()
    {
        // green 0, red 9, 200 m 12, green 17.5, red 26.6, 200 m 30, green 35.2
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6, 30, 35.2));

        TimingSession session = tracker.ToTimingSession(PursuitLines, null);

        Assert.Equal(T0.UtcDateTime, session.StartTime);
        Assert.Equal([9, 8.5, 9.1, 8.6], Seconds(session));
    }

    [Fact]
    public void AllPoints_GiveASplitPerPassing()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5));

        TimingSession session = tracker.ToTimingSession(AllPoints, null);

        Assert.Equal([9, 3, 5.5], Seconds(session));
    }

    [Fact]
    public void OneLine_GivesFullLaps()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6, 30, 35.2));

        TimingSession session = tracker.ToTimingSession(new LiveSplitSource.Points(new HashSet<Guid> { Green }), null);

        Assert.Equal([17.5, 17.7], Seconds(session));
    }

    [Fact]
    public void Item_GivesItsResultsInEndOrder()
    {
        LiveSessionTracker tracker = Tracking([], [Entry(2, 40, 57.6), Entry(1, 20, 37.9), Entry(3, 60, 61, Guid.NewGuid())]);

        TimingSession session = tracker.ToTimingSession(new LiveSplitSource.Item(Lap250), Target(17.8));

        Assert.Equal(T0.UtcDateTime.AddSeconds(20), session.StartTime);
        Assert.Equal([17.9, 17.6], Seconds(session));
        Assert.Equal([0.1, -0.2], session.Splits.Select(x => Math.Round(x.DeltaTarget.TotalSeconds, 3)));
    }

    [Fact]
    public void Splits_ComparedWithTarget()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5));

        TimingSession session = tracker.ToTimingSession(PursuitLines, Target(9));

        Assert.True(session.HasTarget);
        Assert.Equal([0, -0.5], session.Splits.Select(x => Math.Round(x.DeltaTarget.TotalSeconds, 3)));
    }

    [Fact]
    public void ChangedSample_ReplacesTheOldOne()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12));

        // A late passing moved the red line passing.
        tracker.Apply(new LiveSampleReceived(Sample(1, Green, Red, 0, 9.4)), out _);
        tracker.Apply(new LiveSampleReceived(Sample(2, Red, Start200, 9.4, 12)), out _);

        Assert.Equal([9.4, 2.6], Seconds(tracker.ToTimingSession(AllPoints, null)));
    }

    [Fact]
    public void Revised_RemovesRows()
    {
        List<LiveSample> samples = PursuitSamples(0, 9, 12, 17.5);
        LiveSessionTracker tracker = Tracking(samples, [Entry(1, 0, 17.5)]);

        bool changed = tracker.Apply(new LiveRevised(Rider, [samples[2].Id], [Entry(1, 0, 17.5).Id]), out _);

        Assert.True(changed);
        Assert.Equal(2, tracker.Samples.Count);
        Assert.Empty(tracker.Entries);
        Assert.Equal([9, 3], Seconds(tracker.ToTimingSession(AllPoints, null)));
    }

    [Fact]
    public void Revised_OfUnknownRows_ChangesNothing()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9));

        Assert.False(tracker.Apply(new LiveRevised(Rider, [Guid.NewGuid()], []), out _));
    }

    [Fact]
    public void AnotherSession_StartsOverAndIsNew()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12));

        tracker.Apply(new LiveSessionChanged(Rider, Summary(NextSessionId)), out bool newSession);

        Assert.True(newSession);
        Assert.Equal(NextSessionId, tracker.Session.Id);
        Assert.Empty(tracker.Samples);
        Assert.Null(tracker.Latest);
    }

    [Fact]
    public void SameSession_KeepsRows()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12));

        tracker.Apply(new LiveSessionChanged(Rider, Summary() with { DistanceMetres = 6000 }), out bool newSession);

        Assert.False(newSession);
        Assert.Equal(2, tracker.Samples.Count);
        Assert.Equal(6000, tracker.Session.DistanceMetres);
    }

    [Fact]
    public void SessionEnded_IsNotANewSession()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9));

        tracker.Apply(new LiveSessionChanged(Rider, null), out bool newSession);

        Assert.False(newSession);
        Assert.Null(tracker.Session);
        Assert.Empty(tracker.Samples);
    }

    [Fact]
    public void FirstSessionSeen_IsNotNew()
    {
        LiveSessionTracker tracker = new();

        tracker.Apply(new LiveSessionChanged(Rider, Summary()), out bool newSession);

        Assert.False(newSession);
        Assert.Equal(Rider, tracker.RiderId);
    }

    [Fact]
    public void OtherRiders_AreIgnored()
    {
        LiveSessionTracker tracker = new(Rider);

        Assert.False(tracker.Apply(new LiveSessionChanged(OtherRider, Summary()), out _));
        Assert.False(tracker.Apply(new LiveSampleReceived(Sample(1, Green, Red, 0, 9, OtherRider)), out _));
        Assert.Null(tracker.Session);
        Assert.Empty(tracker.Samples);
    }

    [Fact]
    public void RowsOfAnotherSession_AreIgnored()
    {
        LiveSessionTracker tracker = Tracking([]);

        Assert.False(tracker.Apply(new LiveSampleReceived(Sample(1, Green, Red, 0, 9, session: NextSessionId)), out _));
    }

    [Fact]
    public void Latest_IsTheNewestEnd()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12), [Entry(1, 0, 10)]);

        Assert.Equal(T0.AddSeconds(12), tracker.Latest);
    }

    [Fact]
    public void Heartbeat_ChangesNothing()
    {
        LiveSessionTracker tracker = Tracking([]);

        Assert.False(tracker.Apply(new LiveHeartbeat(), out _));
    }

    [Fact]
    public void Resync_KeepsSessionAndDropsRows()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12));

        tracker.Resync();

        Assert.Equal(SessionId, tracker.Session.Id);
        Assert.Empty(tracker.Samples);
        Assert.Null(tracker.Latest);
    }

    [Fact]
    public void Snapshot_ReplacesState()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12));

        tracker.Apply(new LiveSnapshot(Summary(NextSessionId), [Sample(7, Green, Red, 100, 109, session: NextSessionId)], [], T0.AddSeconds(109)));

        Assert.Equal(NextSessionId, tracker.Session.Id);
        Assert.Single(tracker.Samples);
        Assert.Equal(T0.AddSeconds(109), tracker.Latest);
    }

    [Fact]
    public void NoSession_GivesAnIdleTimingSession()
    {
        TimingSession session = new LiveSessionTracker().ToTimingSession(PursuitLines, null);

        Assert.False(session.IsRunning);
        Assert.False(session.HasSplits);
    }

    [Fact]
    public void PointSources_CompareByTheirPoints()
    {
        Assert.Equal(PursuitLines, new LiveSplitSource.Points(new HashSet<Guid> { Red, Green }));
        Assert.NotEqual(PursuitLines, LiveSplitSource.Points.FirstPassed);
    }

    [Fact]
    public void LapLine_OtherPointsDontSplit()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6));

        // Laps green to green count towards the target as a whole.
        TimingSession session = tracker.ToTimingSession(GreenLine, Target(17));

        Assert.Equal([17.5], Seconds(session));
        Assert.Equal([0.5], session.Splits.Select(x => Math.Round(x.DeltaTarget.TotalSeconds, 3)));
    }

    [Fact]
    public void Intermediate_IsTheTimeSinceTheLastLapPassing()
    {
        // green 0, red 9, 200 m 12, green 17.5, red 26.6, 200 m 30
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6, 30));

        LiveIntermediate intermediate = tracker.Intermediate(GreenLine);

        Assert.Equal(Start200, intermediate.CoursePointId);
        Assert.Equal(T0.UtcDateTime.AddSeconds(30), intermediate.Time);
        Assert.Equal(12.5, Math.Round(intermediate.SinceLap.TotalSeconds, 3));
    }

    [Fact]
    public void Intermediate_IsNullAtTheLapLineOrBeforeIt()
    {
        Assert.Null(Tracking(PursuitSamples(0, 9, 12, 17.5)).Intermediate(GreenLine));
        Assert.Null(Tracking([Sample(1, Red, Start200, 0, 3)]).Intermediate(GreenLine));
        Assert.Null(new LiveSessionTracker().Intermediate(GreenLine));
        Assert.Null(Tracking(PursuitSamples(0, 9)).Intermediate(new LiveSplitSource.Item(Lap250)));
    }

    [Fact]
    public void HiddenPoints_ShowNoIntermediate()
    {
        // green 0, red 9, 200 m 12, green 17.5, red 26.6, 200 m 30
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6, 30));
        LiveSplitSource hiding200 = new LiveSplitSource.Points(new HashSet<Guid> { Green }, new HashSet<Guid> { Start200 });

        // Past the 200 m start, the red line is still the newest shown.
        Assert.Equal(Red, tracker.Intermediate(hiding200).CoursePointId);
        Assert.Equal(9.1, Math.Round(tracker.Intermediate(hiding200).SinceLap.TotalSeconds, 3));
        Assert.Null(Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6, 30)).Intermediate(
            new LiveSplitSource.Points(new HashSet<Guid> { Green }, new HashSet<Guid> { Red, Start200 })));
    }

    [Fact]
    public void FirstPassed_TriggersLapsWhenNoPointIsKnown()
    {
        // Starts at red: red 0, 200 m 3, green 11.5, red 20.6
        LiveSessionTracker tracker = Tracking([Sample(1, Red, Start200, 0, 3), Sample(2, Start200, Green, 3, 11.5), Sample(3, Green, Red, 11.5, 20.6)]);

        Assert.Equal([20.6], Seconds(tracker.ToTimingSession(LiveSplitSource.Points.FirstPassed, null)));
        Assert.Null(tracker.Intermediate(LiveSplitSource.Points.FirstPassed));
    }

    [Fact]
    public void Since_HidesEarlierPassingsAndResults()
    {
        LiveSessionTracker tracker = Tracking(PursuitSamples(0, 9, 12, 17.5, 26.6, 30, 35.2), [Entry(1, 0, 17.5), Entry(2, 17.5, 35.2)]);
        tracker.Since = T0.AddSeconds(12);

        Assert.Equal([17.7], Seconds(tracker.ToTimingSession(GreenLine, null)));
        Assert.Equal(T0.UtcDateTime.AddSeconds(17.5), tracker.ToTimingSession(GreenLine, null).StartTime);

        tracker.Since = T0.AddSeconds(17.5);
        Assert.Equal([17.7], Seconds(tracker.ToTimingSession(new LiveSplitSource.Item(Lap250), null)));
    }

    private static TimingTarget Target(double seconds) => new() { Target = TimeSpan.FromSeconds(seconds) };
}
