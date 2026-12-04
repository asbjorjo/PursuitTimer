using System.Net.Http;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using PursuitTimer.Storage;

namespace PursuitTimer.Live;

/// <summary>The line whose passings trigger laps, in words a rider picks from.</summary>
public enum LiveSplitChoice
{
    /// <summary>Laps at the green pursuit line.</summary>
    GreenLine,
    /// <summary>Laps at the red pursuit line.</summary>
    RedLine,
}

/// <summary>
/// Live timing settings: on or off, the rider followed (null: the signed-in rider) and the lap line.
/// </summary>
public sealed record LiveSettings(bool Enabled, Guid? RiderId, string RiderName, LiveSplitChoice Splits)
{
    public static LiveSettings Default { get; } = new(false, null, null, LiveSplitChoice.GreenLine);
}

public class LiveSettingsStore
{
    internal const string KeyEnabled = "LiveEnabled";
    internal const string KeyRiderId = "LiveRiderId";
    internal const string KeyRiderName = "LiveRiderName";
    internal const string KeySplits = "LiveSplits";

    private readonly IKeyValueStore _store;

    public LiveSettingsStore(IKeyValueStore store)
    {
        _store = store;
    }

    public LiveSettings Get()
    {
        string rider = _store.Get<string>(KeyRiderId, null);
        string splits = _store.Get<string>(KeySplits, null);

        return new LiveSettings(
            _store.Get(KeyEnabled, false),
            Guid.TryParse(rider, out Guid id) ? id : null,
            Guid.TryParse(rider, out _) ? _store.Get<string>(KeyRiderName, null) : null,
            Enum.TryParse(splits, out LiveSplitChoice choice) && Enum.IsDefined(choice) ? choice : LiveSplitChoice.GreenLine);
    }

    public void Save(LiveSettings value)
    {
        _store.Set(KeyEnabled, value.Enabled);
        _store.Set(KeyRiderId, value.RiderId?.ToString() ?? string.Empty);
        _store.Set(KeyRiderName, value.RiderName ?? string.Empty);
        _store.Set(KeySplits, value.Splits.ToString());
    }
}

/// <summary>
/// Turns a <see cref="LiveSplitChoice"/> into the timing points that trigger laps, from the names of the
/// points the rider passed. Tracks name their pursuit lines by colour, in English or Norwegian.
/// </summary>
public static partial class LiveSplitPoints
{
    [GeneratedRegex(@"\b(green|gr[øo]nn?t?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex GreenName();

    [GeneratedRegex(@"\b(red|r[øo]dt?)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RedName();

    public static bool IsGreen(string name) => name is not null && GreenName().IsMatch(name);

    public static bool IsRed(string name) => name is not null && RedName().IsMatch(name);

    /// <summary>
    /// The split source for a choice. When no point carries the colour the choice needs (names not
    /// known yet, or the track names its lines otherwise), the first point passed triggers laps.
    /// </summary>
    public static LiveSplitSource Resolve(LiveSplitChoice choice, IReadOnlyDictionary<Guid, string> pointNames)
    {
        Func<string, bool> matches = choice == LiveSplitChoice.RedLine ? IsRed : IsGreen;
        HashSet<Guid> points = [.. pointNames.Where(x => matches(x.Value)).Select(x => x.Key)];

        return new LiveSplitSource.Points(points);
    }
}

/// <summary>
/// Names of timing points (course points), read once each from VeloTime's public Facilities API,
/// such as <c>https://api.development.veloti.me/api/facilities/</c>.
/// </summary>
public class CoursePointNames
{
    private sealed record CoursePoint(Guid Id, string Name);

    private readonly HttpClient _http;
    private readonly Dictionary<Guid, string> _names = [];
    private readonly SemaphoreSlim _lock = new(1, 1);

    public CoursePointNames(HttpClient http)
    {
        _http = http;
    }

    /// <summary>
    /// Names for the given points, reading the ones not known yet. A point whose name can't be read
    /// is left out and tried again next time.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, string>> GetAsync(IEnumerable<Guid> ids, CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            foreach (Guid id in ids.Distinct().Where(x => !_names.ContainsKey(x)).ToList())
            {
                try
                {
                    CoursePoint point = await _http.GetFromJsonAsync<CoursePoint>($"coursepoint/{id}", LiveEventParser.Json, cancellationToken);
                    if (point is not null) _names[id] = point.Name ?? string.Empty;
                }
                catch (Exception e) when (e is HttpRequestException or System.Text.Json.JsonException)
                {
                    // Not now; asked again with the next passing.
                }
            }

            return new Dictionary<Guid, string>(_names);
        }
        finally
        {
            _lock.Release();
        }
    }
}
