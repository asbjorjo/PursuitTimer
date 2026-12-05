using System.Net.Http;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using PursuitTimer.Storage;

namespace PursuitTimer.Live;

/// <summary>
/// Live timing settings: on or off, the rider followed (null: the signed-in rider), the timing point
/// that triggers laps (null: the green line) and the points not shown as intermediates.
/// </summary>
public sealed record LiveSettings(bool Enabled, Guid? RiderId, string RiderName, Guid? LapPoint, IReadOnlySet<Guid> HiddenPoints)
{
    public static LiveSettings Default { get; } = new(false, null, null, null, null);

    /// <summary>Points passed that don't show the time since the lap began. Never null.</summary>
    public IReadOnlySet<Guid> HiddenPoints { get; init; } = HiddenPoints ?? new HashSet<Guid>();

    // Records compare sets by reference; compare their contents instead.
    public bool Equals(LiveSettings other) =>
        other is not null && Enabled == other.Enabled && RiderId == other.RiderId && RiderName == other.RiderName
        && LapPoint == other.LapPoint && HiddenPoints.SetEquals(other.HiddenPoints);

    public override int GetHashCode() => HashCode.Combine(Enabled, RiderId, LapPoint, HiddenPoints.Count);
}

/// <summary>A timing point on a track, in track order.</summary>
public sealed record LiveTrackPoint(Guid Id, string Name);

/// <summary>VeloTime couldn't answer a request now; the message says what went wrong, for the rider.</summary>
public class LiveFetchException(string message, Exception inner = null) : Exception(message, inner);

/// <summary>A facility (velodrome) on VeloTime.</summary>
public sealed record LiveFacility(Guid Id, string Name);

/// <summary>The timing points of the chosen facility, or the one last ridden with live timing, read from its layouts.</summary>
public sealed record LiveTrack(Guid FacilityId, IReadOnlyList<LiveTrackPoint> Points);

public class LiveSettingsStore
{
    internal const string KeyEnabled = "LiveEnabled";
    internal const string KeyRiderId = "LiveRiderId";
    internal const string KeyRiderName = "LiveRiderName";
    internal const string KeyLapPoint = "LiveLapPoint";
    internal const string KeyHiddenPoints = "LiveHiddenPoints";
    internal const string KeyTrack = "LiveTrack";

    private readonly IKeyValueStore _store;

    public LiveSettingsStore(IKeyValueStore store)
    {
        _store = store;
    }

    public LiveSettings Get()
    {
        string rider = _store.Get<string>(KeyRiderId, null);
        string lap = _store.Get<string>(KeyLapPoint, null);
        string hidden = _store.Get<string>(KeyHiddenPoints, null) ?? string.Empty;

        return new LiveSettings(
            _store.Get(KeyEnabled, false),
            Guid.TryParse(rider, out Guid id) ? id : null,
            Guid.TryParse(rider, out _) ? _store.Get<string>(KeyRiderName, null) : null,
            Guid.TryParse(lap, out Guid point) ? point : null,
            hidden.Split(',').Select(x => Guid.TryParse(x, out Guid g) ? g : Guid.Empty).Where(x => x != Guid.Empty).ToHashSet());
    }

    public void Save(LiveSettings value)
    {
        _store.Set(KeyEnabled, value.Enabled);
        _store.Set(KeyRiderId, value.RiderId?.ToString() ?? string.Empty);
        _store.Set(KeyRiderName, value.RiderName ?? string.Empty);
        _store.Set(KeyLapPoint, value.LapPoint?.ToString() ?? string.Empty);
        _store.Set(KeyHiddenPoints, string.Join(',', value.HiddenPoints.Order()));
    }

    /// <summary>The track last ridden, or null before the first live session.</summary>
    public LiveTrack GetTrack()
    {
        string json = _store.Get<string>(KeyTrack, null);
        if (string.IsNullOrEmpty(json)) return null;

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<LiveTrack>(json, LiveEventParser.Json);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }

    public void SaveTrack(LiveTrack track) =>
        _store.Set(KeyTrack, System.Text.Json.JsonSerializer.Serialize(track, LiveEventParser.Json));
}

/// <summary>
/// Turns the live settings into the timing points that trigger laps. Tracks name their pursuit
/// lines by colour, in English or Norwegian; the green line is the default.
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
    /// The split source for the settings, given the names of the points known on this track. The
    /// chosen lap point is used unless the track is known and doesn't have it (another track).
    /// Otherwise the green line is, and when no point is called green, the first point passed.
    /// </summary>
    public static LiveSplitSource Resolve(LiveSettings settings, IReadOnlyDictionary<Guid, string> pointNames)
    {
        HashSet<Guid> laps = settings.LapPoint is Guid lap && (pointNames.Count == 0 || pointNames.ContainsKey(lap))
            ? [lap]
            : [.. pointNames.Where(x => IsGreen(x.Value)).Select(x => x.Key)];

        return new LiveSplitSource.Points(laps, settings.HiddenPoints);
    }
}

/// <summary>
/// Timing points (course points) from VeloTime's public Facilities API, such as
/// <c>https://api.development.veloti.me/api/facilities/</c>: names, read once each, and the
/// points of a facility's layouts.
/// </summary>
public class CoursePointNames
{
    private sealed record CoursePoint(Guid Id, string Name);
    private sealed record Segment(int Order, CoursePoint Start, CoursePoint End);
    private sealed record Layout(List<Segment> Segments, bool InUse = true);

    private readonly HttpClient _http;
    private readonly IAccessTokenProvider _tokens;
    private readonly Dictionary<Guid, string> _names = [];
    private readonly SemaphoreSlim _lock = new(1, 1);

    /// <param name="tokens">
    /// When given and signed in, a request VeloTime refuses without a token is tried again with the
    /// rider's token. The Facilities API is public, so it isn't sent otherwise.
    /// </param>
    public CoursePointNames(HttpClient http, IAccessTokenProvider tokens = null)
    {
        _http = http;
        _tokens = tokens;
    }

    private async Task<T> GetJsonAsync<T>(string path, CancellationToken cancellationToken)
    {
        HttpResponseMessage response = await _http.GetAsync(path, cancellationToken);
        try
        {
            if (response.StatusCode is System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Forbidden && _tokens is not null)
            {
                string token = await _tokens.GetAccessTokenAsync(cancellationToken);
                using HttpRequestMessage request = new(HttpMethod.Get, path);
                request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", token);
                response.Dispose();
                response = await _http.SendAsync(request, cancellationToken);
            }

            response.EnsureSuccessStatusCode();
            return await response.Content.ReadFromJsonAsync<T>(LiveEventParser.Json, cancellationToken);
        }
        finally
        {
            response.Dispose();
        }
    }

    /// <summary>Failures that mean "not now": offline, slow, refused or an unexpected answer.</summary>
    private static bool Unavailable(Exception e, CancellationToken cancellationToken) =>
        e is HttpRequestException or System.Text.Json.JsonException or NotSupportedException or LiveFeedException
        || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested);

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
                    CoursePoint point = await GetJsonAsync<CoursePoint>($"coursepoint/{id}", cancellationToken);
                    if (point is not null) _names[id] = point.Name ?? string.Empty;
                }
                catch (Exception e) when (Unavailable(e, cancellationToken))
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

    /// <summary>The facilities on VeloTime, by name.</summary>
    /// <exception cref="LiveFetchException">They can't be read now; the message says why.</exception>
    public async Task<IReadOnlyList<LiveFacility>> GetFacilitiesAsync(CancellationToken cancellationToken)
    {
        List<LiveFacility> facilities = await FetchAsync<List<LiveFacility>>("facility", cancellationToken);
        return [.. (facilities ?? []).Where(x => x is not null && x.Id != Guid.Empty)
            .OrderBy(x => x.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>
    /// Reads JSON, turning every failure but the caller's cancellation into a
    /// <see cref="LiveFetchException"/> that names the address and what went wrong.
    /// </summary>
    private async Task<T> FetchAsync<T>(string path, CancellationToken cancellationToken)
    {
        Uri address = _http.BaseAddress is null ? new Uri(path, UriKind.RelativeOrAbsolute) : new Uri(_http.BaseAddress, path);
        try
        {
            return await GetJsonAsync<T>(path, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode status)
        {
            throw new LiveFetchException($"HTTP {(int)status} {status}, {address}", e);
        }
        catch (OperationCanceledException e)
        {
            throw new LiveFetchException($"No answer in time, {address}", e);
        }
        catch (Exception e)
        {
            throw new LiveFetchException($"{e.GetType().Name}: {e.Message} ({address})", e);
        }
    }

    /// <summary>Why the last read of a track failed, or null.</summary>
    public string LastTrackFailure { get; private set; }

    /// <summary>
    /// The timing points of a facility, in track order: layouts in use first, each along its
    /// segments. Null when they can't be read now.
    /// </summary>
    public async Task<LiveTrack> GetTrackAsync(Guid facilityId, CancellationToken cancellationToken)
    {
        List<Layout> layouts;
        try
        {
            layouts = await FetchAsync<List<Layout>>($"facility/{facilityId}/layouts", cancellationToken);
            LastTrackFailure = null;
        }
        catch (LiveFetchException e)
        {
            LastTrackFailure = e.Message;
            return null;
        }
        if (layouts is null) return null;

        List<LiveTrackPoint> points = [];
        foreach (Segment segment in layouts.OrderBy(x => !x.InUse).SelectMany(x => (x.Segments ?? []).OrderBy(y => y.Order)))
        {
            foreach (CoursePoint point in new[] { segment.Start, segment.End })
            {
                if (point is not null && points.All(x => x.Id != point.Id)) points.Add(new LiveTrackPoint(point.Id, point.Name ?? string.Empty));
            }
        }

        await _lock.WaitAsync(cancellationToken);
        try
        {
            foreach (LiveTrackPoint point in points) _names[point.Id] = point.Name;
        }
        finally
        {
            _lock.Release();
        }

        return new LiveTrack(facilityId, points);
    }
}
