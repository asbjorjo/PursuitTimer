namespace PursuitTimer.Models;

public record SessionSummary(string Id, DateTime StartTime, int SplitCount, TimeSpan Total, TimeSpan Target)
{
    public DateTime LocalStartTime => StartTime.ToLocalTime();

    public bool HasTarget => Target > TimeSpan.Zero;

    /// <summary>
    /// Total time with hours shown once a session passes an hour.
    /// </summary>
    public string TotalText => Total.TotalHours >= 1
        ? $"{(int)Total.TotalHours}:{Total.ToString(@"mm\:ss\.fff")}"
        : Total.ToString(@"mm\:ss\.fff");
}
