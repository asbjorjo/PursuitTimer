namespace PursuitTimer.Models;

public record SessionSummary(string Id, DateTime StartTime, int SplitCount, TimeSpan Total, TimeSpan Target)
{
    public DateTime LocalStartTime => StartTime.ToLocalTime();

    public bool HasTarget => Target > TimeSpan.Zero;
}
