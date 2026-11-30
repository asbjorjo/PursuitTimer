using PursuitTimer.Models;

namespace PursuitTimer.UITests;

/// <summary>
/// Believable pursuit sessions for the store screenshots: lap times on 250 m and
/// 200 m tracks, with a slow first lap from the standing start. Dates are counted
/// back from today, so the history never looks old.
/// </summary>
internal static class ScreenshotSessions
{
    /// <summary>
    /// A 4 km pursuit on a 250 m track, ten laps in. With <paramref name="lastLapOnTarget"/>
    /// false it has one more lap, which is too slow.
    /// </summary>
    public static TimingSession Live(bool lastLapOnTarget)
    {
        double[] laps = [22.48, 16.21, 15.86, 15.93, 16.04, 15.97, 16.08, 15.91, 16.12, 16.02];
        if (!lastLapOnTarget) laps = [.. laps, 16.41];

        return Session(DateTime.UtcNow.AddMinutes(-12), Target(16.00, under: 0.20, over: 0.30), laps);
    }

    /// <summary>
    /// Earlier sessions on both track lengths.
    /// </summary>
    public static IEnumerable<TimingSession> History()
    {
        DateTime today = DateTime.UtcNow.Date;

        // 3 km on a 200 m track: 15 laps.
        yield return Session(today.AddDays(-2).AddHours(17).AddMinutes(32), Target(13.50, under: 0.15, over: 0.25),
            [17.92, 13.71, 13.38, 13.44, 13.52, 13.47, 13.55, 13.49, 13.58, 13.61, 13.53, 13.66, 13.59, 13.72, 13.48]);

        // 4 km on a 250 m track: 16 laps.
        yield return Session(today.AddDays(-5).AddHours(18).AddMinutes(5), Target(16.20, under: 0.20, over: 0.30),
            [22.61, 16.48, 16.12, 16.05, 16.18, 16.22, 16.15, 16.31, 16.27, 16.19, 16.36, 16.29, 16.41, 16.33, 16.38, 16.02]);

        // 4 km on a 200 m track: 20 laps.
        yield return Session(today.AddDays(-9).AddHours(17).AddMinutes(47), Target(13.80, under: 0.15, over: 0.25),
            [18.35, 14.02, 13.74, 13.69, 13.81, 13.77, 13.85, 13.79, 13.88, 13.83, 13.91, 13.86, 13.94, 13.89, 13.97, 14.04, 13.92, 14.08, 13.99, 13.71]);

        // 3 km on a 250 m track: 12 laps.
        yield return Session(today.AddDays(-14).AddHours(16).AddMinutes(58), Target(16.80, under: 0.20, over: 0.30),
            [23.14, 17.02, 16.71, 16.78, 16.85, 16.74, 16.92, 16.81, 16.88, 16.97, 16.83, 16.59]);
    }

    private static TimingTarget Target(double seconds, double under, double over) => new()
    {
        Target = TimeSpan.FromSeconds(seconds),
        ToleranceUnder = TimeSpan.FromSeconds(under),
        ToleranceOver = TimeSpan.FromSeconds(over),
    };

    private static TimingSession Session(DateTime startUtc, TimingTarget target, double[] laps)
    {
        TimingSession session = new() { Target = target };
        session.AddSplit(startUtc);

        DateTime time = startUtc;
        foreach (double lap in laps)
        {
            // Whole milliseconds, so the app shows exactly these hundredths.
            time = time.AddMilliseconds(Math.Round(lap * 1000));
            session.AddSplit(time);
        }

        return session;
    }
}
