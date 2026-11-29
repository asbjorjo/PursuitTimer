using System.Text.RegularExpressions;

namespace PursuitTimer.Helpers;

public static partial class ColorHelper
{
    /// <summary>
    /// Black or white, whichever has the higher WCAG contrast ratio against the background.
    /// </summary>
    public static Color ReadableTextColor(Color background)
    {
        double luminance = RelativeLuminance(background);
        double contrastWhite = 1.05 / (luminance + 0.05);
        double contrastBlack = (luminance + 0.05) / 0.05;

        return contrastWhite >= contrastBlack ? Colors.White : Colors.Black;
    }

    public static double RelativeLuminance(Color color)
    {
        return 0.2126 * Linear(color.Red) + 0.7152 * Linear(color.Green) + 0.0722 * Linear(color.Blue);
    }

    private static double Linear(float channel)
    {
        return channel <= 0.03928 ? channel / 12.92 : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    /// <summary>
    /// Two colors are the same when they look the same, that is when their #RRGGBB values match.
    /// </summary>
    public static bool SameColor(Color a, Color b)
    {
        if (a is null || b is null) return false;
        return string.Equals(ToHex(a), ToHex(b), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Which of the three split states share a color, if any.
    /// </summary>
    public static ColorClash FindClash(Color above, Color within, Color below)
    {
        bool aboveWithin = SameColor(above, within);
        bool aboveBelow = SameColor(above, below);
        bool withinBelow = SameColor(within, below);

        if (aboveWithin && aboveBelow) return ColorClash.All;
        if (aboveWithin) return ColorClash.AboveWithin;
        if (aboveBelow) return ColorClash.AboveBelow;
        if (withinBelow) return ColorClash.WithinBelow;
        return ColorClash.None;
    }

    public static string ToHex(Color color)
    {
        return color.ToArgbHex();
    }

    /// <summary>
    /// Parses #RRGGBB or RRGGBB. Returns false for anything else.
    /// </summary>
    public static bool TryParseHex(string text, out Color color)
    {
        color = null;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string hex = text.Trim().TrimStart('#');
        if (!HexPattern().IsMatch(hex)) return false;

        color = Color.FromArgb("#FF" + hex);
        return true;
    }

    public static (float Hue, float Saturation, float Value) ToHsv(Color color)
    {
        float r = color.Red, g = color.Green, b = color.Blue;
        float max = Math.Max(r, Math.Max(g, b));
        float min = Math.Min(r, Math.Min(g, b));
        float delta = max - min;

        float hue = 0;
        if (delta > 0)
        {
            if (max == r) hue = (g - b) / delta % 6;
            else if (max == g) hue = (b - r) / delta + 2;
            else hue = (r - g) / delta + 4;

            hue /= 6;
            if (hue < 0) hue += 1;
        }

        float saturation = max == 0 ? 0 : delta / max;

        return (hue, saturation, max);
    }

    [GeneratedRegex("^[0-9a-fA-F]{6}$")]
    private static partial Regex HexPattern();
}
