using PursuitTimer.Live;

namespace PursuitTimer.Models;

/// <summary>A rider live timing can follow: the signed-in rider (no id) or a coached rider.</summary>
public record LiveRiderOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

/// <summary>A timing point that can trigger laps; no id is the green line, found by its name.</summary>
public record LiveLapOption(Guid? Id, string Label)
{
    public override string ToString() => Label;
}

/// <summary>A timing point on the track, shown or not as an intermediate.</summary>
public partial class LiveIntermediateOption(Guid id, string name, bool shown) : ObservableObject
{
    public Guid Id { get; } = id;

    public string Name { get; } = name;

    [ObservableProperty]
    public partial bool Shown { get; set; } = shown;
}

/// <summary>A facility to choose the track from, with its name.</summary>
public record LiveFacilityOption(Guid Id, string Name)
{
    public override string ToString() => Name;
}
