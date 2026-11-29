namespace PursuitTimer.Models;

/// <summary>
/// Appearance settings for the timing page. Above, Within and Below are the background
/// colors for a split that is above, within or below the target tolerance.
/// </summary>
public record TimingSettings(bool Monochrome, Color Above, Color Within, Color Below)
{
    public static TimingSettings Default { get; } = new(false, Colors.Red, Colors.Lime, Colors.Yellow);
}
