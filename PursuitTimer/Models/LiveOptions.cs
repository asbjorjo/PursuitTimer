using PursuitTimer.Live;

namespace PursuitTimer.Models;

/// <summary>A rider live timing can follow: the signed-in rider (no id) or a coached rider.</summary>
public record LiveRiderOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>Which passings become splits, with its label.</summary>
public record LiveSplitOption(LiveSplitChoice Choice, string Label)
{
    public override string ToString() => Label;
}
