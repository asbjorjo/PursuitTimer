using PursuitTimer.Storage;

namespace PursuitTimer.Helpers;

/// <summary>
/// The live session, kept in timingsession.json under AppDataDirectory.
/// The logic lives in <see cref="TimingSessionStore"/>.
/// </summary>
public static class TimingSessionHelper
{
    internal static TimingSessionStore Store { get; } = new(
        FilePathHelper.GetFilePath("timingsession.json"),
        SessionHistoryHelper.Store,
        TimingTargetHelper.Store,
        SettingsHelper.Store);

    public static TimingSession GetTimingSession() => Store.GetTimingSession();

    public static void SaveTimingSession(TimingSession value) => Store.SaveTimingSession(value);

    public static TimingSession ResetTimingSession() => Store.ResetTimingSession();
}
