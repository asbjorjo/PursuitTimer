namespace PursuitTimer.Live;

/// <summary>
/// Which passings of a live session become splits on the timing screen.
/// </summary>
public abstract record LiveSplitSource
{
    /// <summary>A split at every timing point the rider passes.</summary>
    public static LiveSplitSource EveryPoint { get; } = new Points(new HashSet<Guid>());

    /// <summary>
    /// A split between consecutive passings of the chosen timing points, such as the green and red
    /// pursuit lines for half laps, or one line for full laps. No points means every point.
    /// </summary>
    public sealed record Points(IReadOnlySet<Guid> CoursePointIds) : LiveSplitSource
    {
        public bool Includes(Guid coursePointId) => CoursePointIds.Count == 0 || CoursePointIds.Contains(coursePointId);

        // Records compare sets by reference; compare their contents instead.
        public bool Equals(Points other) => other is not null && CoursePointIds.SetEquals(other.CoursePointIds);

        public override int GetHashCode() => CoursePointIds.Count;
    }

    /// <summary>A split for every result of one statistics item, such as a 250 m lap.</summary>
    public sealed record Item(Guid StatisticsItemId) : LiveSplitSource;
}
