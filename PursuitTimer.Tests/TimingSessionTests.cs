using System.Text.Json;
using static PursuitTimer.Tests.TestData;

namespace PursuitTimer.Tests;

public class TimingSessionTests
{
    [Fact]
    public void NewSession_IsNotRunning()
    {
        TimingSession session = new();

        Assert.False(session.IsRunning);
        Assert.False(session.HasSplits);
        Assert.False(session.HasTarget);
    }

    [Fact]
    public void FirstTap_StartsSessionWithoutSplit()
    {
        TimingSession session = new();

        session.AddSplit(Start);

        Assert.True(session.IsRunning);
        Assert.Equal(Start, session.StartTime);
        Assert.Empty(session.Splits);
    }

    [Fact]
    public void FirstSplit_IsMeasuredFromStart()
    {
        TimingSession session = Session(null, 12.5);

        TimingSplit split = Assert.Single(session.Splits);
        Assert.Equal(TimeSpan.FromSeconds(12.5), split.Split);
        Assert.Equal(Start.AddSeconds(12.5), split.Time);
        Assert.Equal(TimeSpan.Zero, split.DeltaPrevious);
    }

    [Fact]
    public void LaterSplits_AreMeasuredFromPreviousSplit()
    {
        TimingSession session = Session(null, 12, 11.5, 13);

        Assert.Equal(
            [TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(11.5), TimeSpan.FromSeconds(13)],
            session.Splits.Select(x => x.Split));
        Assert.Equal(
            [TimeSpan.Zero, TimeSpan.FromSeconds(-0.5), TimeSpan.FromSeconds(1.5)],
            session.Splits.Select(x => x.DeltaPrevious));
    }

    [Fact]
    public void WithoutTarget_DeltaTargetIsZero()
    {
        TimingSession session = Session(null, 12, 13);

        Assert.All(session.Splits, x => Assert.Equal(TimeSpan.Zero, x.DeltaTarget));
    }

    [Fact]
    public void WithTarget_DeltaTargetIsSplitMinusTarget()
    {
        TimingSession session = Session(Target(12), 12.25, 11.5);

        Assert.True(session.HasTarget);
        Assert.Equal(
            [TimeSpan.FromSeconds(0.25), TimeSpan.FromSeconds(-0.5)],
            session.Splits.Select(x => x.DeltaTarget));
    }

    [Fact]
    public void ChangeTarget_KeepsEarlierDeltasAndAppliesToLaterSplits()
    {
        TimingSession session = Session(Target(12), 13);

        session.ChangeTarget(Target(14));
        session.AddSplit(session.Splits[^1].Time.AddSeconds(13));

        Assert.Equal(TimeSpan.FromSeconds(1), session.Splits[0].DeltaTarget);
        Assert.Equal(TimeSpan.FromSeconds(-1), session.Splits[1].DeltaTarget);
        Assert.Equal(TimeSpan.FromSeconds(14), session.Target.Target);
        Assert.True(session.IsRunning);
    }

    [Fact]
    public void ChangeTarget_ToZero_RemovesTarget()
    {
        TimingSession session = Session(Target(12), 13);

        session.ChangeTarget(new TimingTarget());

        Assert.False(session.HasTarget);
        Assert.True(session.HasSplits);
    }

    [Fact]
    public void Splits_CannotBeChangedFromOutside()
    {
        TimingSession session = Session(null, 12);

        Assert.Throws<NotSupportedException>(() => ((IList<TimingSplit>)session.Splits).Add(session.Splits[0]));
    }

    [Fact]
    public void Json_RoundTripKeepsEverything()
    {
        TimingSession session = Session(Target(12, 0.5, 0.25), 12.1, 11.9, 12.7);

        TimingSession loaded = JsonSerializer.Deserialize<TimingSession>(JsonSerializer.Serialize(session));

        Assert.Equal(session.StartTime, loaded.StartTime);
        Assert.Equal(session.Target, loaded.Target);
        Assert.Equal(session.Splits, loaded.Splits);
        Assert.True(loaded.IsRunning);
    }

    [Fact]
    public void Json_LoadedSessionCanContinue()
    {
        TimingSession session = Session(Target(12), 12);
        TimingSession loaded = JsonSerializer.Deserialize<TimingSession>(JsonSerializer.Serialize(session));

        loaded.AddSplit(loaded.Splits[^1].Time.AddSeconds(11));

        Assert.Equal(2, loaded.Splits.Count);
        Assert.Equal(TimeSpan.FromSeconds(-1), loaded.Splits[1].DeltaPrevious);
    }

    [Fact]
    public void Json_NotStartedSessionStaysNotStarted()
    {
        TimingSession session = new() { Target = Target(12) };

        TimingSession loaded = JsonSerializer.Deserialize<TimingSession>(JsonSerializer.Serialize(session));

        Assert.False(loaded.IsRunning);
        Assert.Equal(session.Target, loaded.Target);
    }

    [Fact]
    public void TimingTarget_EqualityIsByValue()
    {
        Assert.Equal(Target(12, 0.5, 0.25), Target(12, 0.5, 0.25));
        Assert.NotEqual(Target(12, 0.5, 0.25), Target(12, 0.5, 0.3));
    }

    [Fact]
    public void MeasuredSplit_StartsSessionAtItsStart()
    {
        TimingSession session = new() { Target = Target(12) };

        session.AddSplit(Start.AddSeconds(12.5), TimeSpan.FromSeconds(12.5));

        Assert.True(session.IsRunning);
        Assert.Equal(Start, session.StartTime);
        TimingSplit split = Assert.Single(session.Splits);
        Assert.Equal(TimeSpan.FromSeconds(12.5), split.Split);
        Assert.Equal(TimeSpan.FromSeconds(0.5), split.DeltaTarget);
    }

    [Fact]
    public void MeasuredSplits_KeepTheirOwnDurations()
    {
        TimingSession session = new();

        // Results need not follow each other: the gap between them is not a split.
        session.AddSplit(Start.AddSeconds(12), TimeSpan.FromSeconds(12));
        session.AddSplit(Start.AddSeconds(40), TimeSpan.FromSeconds(11.5));

        Assert.Equal([TimeSpan.FromSeconds(12), TimeSpan.FromSeconds(11.5)], session.Splits.Select(x => x.Split));
        Assert.Equal(TimeSpan.FromSeconds(-0.5), session.Splits.Last().DeltaPrevious);
    }
}
