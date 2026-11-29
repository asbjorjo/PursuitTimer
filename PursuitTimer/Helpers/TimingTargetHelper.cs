using PursuitTimer.Storage;

namespace PursuitTimer.Helpers;

/// <summary>
/// The saved target, kept in Preferences. The logic lives in <see cref="TimingTargetStore"/>.
/// </summary>
public static class TimingTargetHelper
{
    internal static TimingTargetStore Store { get; } = new(PreferencesStore.Default);

    public static TimingTarget GetTimingTarget() => Store.GetTimingTarget();

    public static void SaveTimingTarget(TimingTarget value) => Store.SaveTimingTarget(value);
}
