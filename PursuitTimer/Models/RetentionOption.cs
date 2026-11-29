namespace PursuitTimer.Models;

/// <summary>
/// How long session history is kept. Zero months means forever.
/// </summary>
public record RetentionOption(int Months, string Label)
{
    public override string ToString() => Label;
}
