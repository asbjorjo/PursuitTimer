namespace PursuitTimer.Live;

/// <summary>
/// Which passings of a live session become splits on the timing screen.
/// </summary>
public abstract record LiveSplitSource
{
    /// <summary>
    /// Laps between consecutive passings of the chosen timing points, such as the green line.
    /// Other points passed show the time since the last lap passing. No points (names not known
    /// yet, or no point matched) means the first point passed.
    /// </summary>
    public sealed record Points(IReadOnlySet<Guid> CoursePointIds) : LiveSplitSource
    {
        /// <summary>The first point passed triggers laps.</summary>
        public static Points FirstPassed { get; } = new(new HashSet<Guid>());

        // Records compare sets by reference; compare their contents instead.
        public bool Equals(Points other) => other is not null && CoursePointIds.SetEquals(other.CoursePointIds);

        public override int GetHashCode() => CoursePointIds.Count;
    }

    /// <summary>A split for every result of one statistics item, such as a 250 m lap.</summary>
    public sealed record Item(Guid StatisticsItemId) : LiveSplitSource;
}
