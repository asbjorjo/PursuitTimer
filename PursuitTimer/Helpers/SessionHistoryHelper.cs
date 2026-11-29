using PursuitTimer.Storage;

namespace PursuitTimer.Helpers;

/// <summary>
/// The app's session history, in the sessions folder under AppDataDirectory.
/// The logic lives in <see cref="SessionHistoryStore"/>.
/// </summary>
public static class SessionHistoryHelper
{
    internal static SessionHistoryStore Store { get; } = new(FilePathHelper.GetFilePath("sessions"));

    public static void Archive(TimingSession session, string sourceFile) => Store.Archive(session, sourceFile);

    public static IReadOnlyList<SessionSummary> List() => Store.List();

    public static TimingSession Load(string id) => Store.Load(id);

    public static void Delete(string id) => Store.Delete(id);

    public static void Prune(DateTime? cutoff) => Store.Prune(cutoff);
}
