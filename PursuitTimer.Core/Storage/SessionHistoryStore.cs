using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text.Json;

namespace PursuitTimer.Storage;

/// <summary>
/// Stores finished sessions, one JSON file per session, in one folder. A session's id is its UTC start time, which is also
/// its file name, so ids sort by time and archiving the same session twice
/// replaces the same file.
/// </summary>
public class SessionHistoryStore
{
    internal const string IdFormat = "yyyyMMdd-HHmmssfff";
    private readonly string _directory;

    public SessionHistoryStore(string directory)
    {
        _directory = directory;
    }

    public string Directory => _directory;

    /// <summary>
    /// Moves <paramref name="sourceFile"/>, the saved copy of <paramref name="session"/>,
    /// into history. A rename needs no free space, so this still works on a full
    /// device, and a session can never be left half written. If the move fails,
    /// a fresh copy is written instead.
    /// </summary>
    public void Archive(TimingSession session, string sourceFile)
    {
        if (session == null || !session.HasSplits) return;

        string id = IdFor(session);
        string target = PathFor(id);

        try
        {
            System.IO.Directory.CreateDirectory(_directory);

            if (File.Exists(sourceFile))
            {
                File.Move(sourceFile, target, overwrite: true);
                return;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not move session into history: {ex.Message}");
        }

        try
        {
            File.WriteAllText(target, JsonSerializer.Serialize(session));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not archive session: {ex.Message}");
        }
    }

    public IReadOnlyList<SessionSummary> List()
    {
        if (!System.IO.Directory.Exists(_directory)) return [];

        List<SessionSummary> summaries = [];

        foreach (string file in System.IO.Directory.EnumerateFiles(_directory, "*.json"))
        {
            string id = Path.GetFileNameWithoutExtension(file);
            if (!TryParseId(id, out _)) continue;

            TimingSession session = Read(file);
            if (session == null || !session.HasSplits) continue;

            summaries.Add(new SessionSummary(
                id,
                session.StartTime,
                session.Splits.Count,
                session.Splits.Select(x => x.Split).Sum(),
                session.Target.Target));
        }

        return [.. summaries.OrderByDescending(x => x.Id, StringComparer.Ordinal)];
    }

    public TimingSession Load(string id)
    {
        if (!TryParseId(id, out _)) return null;

        string path = PathFor(id);
        return File.Exists(path) ? Read(path) : null;
    }

    public void Delete(string id)
    {
        if (!TryParseId(id, out _)) return;

        try
        {
            string path = PathFor(id);
            if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Debug.WriteLine($"Could not delete session {id}: {ex.Message}");
        }
    }

    /// <summary>
    /// Deletes sessions that started before <paramref name="cutoff"/>.
    /// Does nothing when the cutoff is null, which means keep forever.
    /// Only file names are read, never the files themselves.
    /// </summary>
    public void Prune(DateTime? cutoff)
    {
        if (cutoff == null || !System.IO.Directory.Exists(_directory)) return;

        DateTime cutoffUtc = cutoff.Value.ToUniversalTime();

        foreach (string file in System.IO.Directory.EnumerateFiles(_directory, "*.json"))
        {
            string id = Path.GetFileNameWithoutExtension(file);
            if (TryParseId(id, out DateTime startTime) && startTime < cutoffUtc)
            {
                Delete(id);
            }
        }
    }

    /// <summary>
    /// The id a session is stored under: its UTC start time.
    /// </summary>
    public static string IdFor(TimingSession session)
    {
        return session.StartTime.ToUniversalTime().ToString(IdFormat, CultureInfo.InvariantCulture);
    }

    private string PathFor(string id) => Path.Combine(_directory, id + ".json");

    // Ids are only ever start times, which also keeps a malformed id from
    // reaching outside the sessions folder.
    internal static bool TryParseId(string id, out DateTime startTime)
    {
        return DateTime.TryParseExact(
            id,
            IdFormat,
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal,
            out startTime);
    }

    // A file that can't be read is skipped and left in place, so a format
    // change can't empty the list. Only the retention setting removes files
    // by age, readable or not.
    private static TimingSession Read(string path)
    {
        try
        {
            TimingSession session = JsonSerializer.Deserialize<TimingSession>(File.ReadAllText(path));

            if (session?.Target == null || session.Splits.Any(x => x == null))
            {
                Debug.WriteLine($"Skipping incomplete session {path}");
                return null;
            }

            return session;
        }
        // Also catches the ArgumentNullException that TimingSession's Splits
        // initializer throws when the file has "Splits": null.
        catch (Exception ex)
        {
            Debug.WriteLine($"Could not read session {path}: {ex.Message}");
            return null;
        }
    }
}
