namespace PursuitTimer.Helpers;

/// <summary>
/// Picks the largest font size at which a piece of text fits in a given area.
/// Text size grows in proportion to font size, so one measurement at a known
/// reference font size is enough to work out the size for any area.
/// </summary>
public static class TextFitHelper
{
    /// <summary>
    /// The share of the area the text may fill, leaving room for font hinting and rounding on the device.
    /// </summary>
    public const double DefaultFill = 0.9;

    /// <summary>
    /// The largest font size at which text measuring <paramref name="textWidth"/> by
    /// <paramref name="textHeight"/> at <paramref name="referenceFontSize"/> fits in the area.
    /// Returns 0 when there is nothing to fit or nowhere to fit it.
    /// </summary>
    public static double FontSize(double textWidth, double textHeight, double referenceFontSize,
        double areaWidth, double areaHeight, double fill = DefaultFill)
    {
        if (!(textWidth > 0) || !(textHeight > 0) || !(referenceFontSize > 0)) return 0;
        if (!(areaWidth > 0) || !(areaHeight > 0)) return 0;
        if (double.IsInfinity(areaWidth) && double.IsInfinity(areaHeight)) return 0;

        double scale = Math.Min(areaWidth / textWidth, areaHeight / textHeight);

        return referenceFontSize * scale * fill;
    }

    /// <summary>
    /// Every text the timing display can show: the start and split labels, and a split
    /// time in each digit, since digits are not always equally wide.
    /// </summary>
    public static IReadOnlyList<string> TimingSamples(string start, string split, string separator = ".")
    {
        var samples = new List<string>();

        if (!string.IsNullOrEmpty(start)) samples.Add(start);
        if (!string.IsNullOrEmpty(split)) samples.Add(split);

        for (char digit = '0'; digit <= '9'; digit++)
        {
            samples.Add($"{digit}{digit}{separator}{digit}{digit}");
        }

        return samples;
    }
}
