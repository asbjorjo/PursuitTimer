namespace PursuitTimer.Helpers;

/// <summary>
/// Picks the timing page's background for the latest split.
/// </summary>
public static class SplitColorHelper
{
    /// <summary>
    /// True when the background shows a split color, which is when the session is
    /// running, has a split, and monochrome is off.
    /// </summary>
    public static bool ShowsSplitColor(TimingSession session, TimingSettings settings)
    {
        return !settings.Monochrome && session.IsRunning && session.HasSplits;
    }

    /// <summary>
    /// The background for the latest split, or transparent when no split color shows.
    /// </summary>
    public static Color Background(TimingSession session, TimingSettings settings)
    {
        if (!ShowsSplitColor(session, settings)) return Colors.Transparent;

        TimingSplit lastsplit = session.Splits[^1];

        if (session.HasTarget)
        {
            // Measure against the session's current target rather than the stored
            // DeltaTarget, so a target changed mid-session re-colors the last split.
            TimeSpan deltaTarget = lastsplit.Split - session.Target.Target;

            if (deltaTarget > session.Target.ToleranceOver)
            {
                return settings.Above;
            }
            else if (session.Target.ToleranceUnder == TimeSpan.Zero || deltaTarget > TimeSpan.Zero - session.Target.ToleranceUnder)
            {
                return settings.Within;
            }
            else
            {
                return settings.Below;
            }
        }

        return lastsplit.DeltaPrevious > TimeSpan.Zero ? settings.Above : settings.Within;
    }
}
