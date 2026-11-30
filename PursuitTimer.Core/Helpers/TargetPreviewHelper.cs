namespace PursuitTimer.Helpers;

/// <summary>
/// Numbers for the Setup page's target preview: the range that counts as within target,
/// and one sample time for each result so the colour chips show what they colour.
/// </summary>
public static class TargetPreviewHelper
{
    /// <summary>How far outside the allowed range the under and over samples sit, in seconds.</summary>
    public const double SampleMargin = 0.2;

    public static (double Low, double High) WithinRange(double target, double toleranceUnder, double toleranceOver)
    {
        return (Math.Max(0, target - toleranceUnder), target + toleranceOver);
    }

    public static (double Under, double Within, double Over) Samples(double target, double toleranceUnder, double toleranceOver)
    {
        (double low, double high) = WithinRange(target, toleranceUnder, toleranceOver);
        return (Math.Max(0, low - SampleMargin), target, high + SampleMargin);
    }
}
