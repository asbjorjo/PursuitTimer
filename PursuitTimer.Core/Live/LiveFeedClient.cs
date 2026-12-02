using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace PursuitTimer.Live;

/// <summary>
/// Supplies a current access token for VeloTime, refreshing it when needed.
/// </summary>
public interface IAccessTokenProvider
{
    ValueTask<string> GetAccessTokenAsync(CancellationToken cancellationToken);
}

/// <summary>A live API call failed with an HTTP status the caller should act on.</summary>
public class LiveFeedException : Exception
{
    public LiveFeedException(HttpStatusCode statusCode)
        : base($"VeloTime answered {(int)statusCode} {statusCode}.")
    {
        StatusCode = statusCode;
    }

    public HttpStatusCode StatusCode { get; }
}

/// <summary>
/// Calls VeloTime's live rider API. The <see cref="HttpClient"/>'s base address is the Statistics API,
/// such as <c>https://api.development.veloti.me/api/statistics/</c>, and it must have no timeout,
/// since a stream stays open for hours.
/// </summary>
public class LiveFeedClient
{
    private readonly HttpClient _http;
    private readonly IAccessTokenProvider _tokens;

    public LiveFeedClient(HttpClient http, IAccessTokenProvider tokens)
    {
        _http = http;
        _tokens = tokens;
    }

    /// <summary>The riders the signed-in coach may follow, by name.</summary>
    public async Task<IReadOnlyList<CoachedRider>> GetCoachedRidersAsync(CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync("me/coached-riders", null, HttpCompletionOption.ResponseContentRead, cancellationToken);
        return await response.Content.ReadFromJsonAsync<List<CoachedRider>>(LiveEventParser.Json, cancellationToken) ?? [];
    }

    /// <summary>
    /// The rider's live session, or null when they are not riding. A null rider is the signed-in rider.
    /// </summary>
    public async Task<LiveSnapshot> GetSnapshotAsync(Guid? riderId, DateTimeOffset? since, CancellationToken cancellationToken)
    {
        string path = $"{RiderPath(riderId)}/live/session";
        if (since is DateTimeOffset value)
        {
            path += $"?since={Uri.EscapeDataString(value.UtcDateTime.ToString("O"))}";
        }

        using HttpResponseMessage response = await SendAsync(path, null, HttpCompletionOption.ResponseContentRead, cancellationToken);
        if (response.StatusCode == HttpStatusCode.NoContent) return null;

        return await response.Content.ReadFromJsonAsync<LiveSnapshot>(LiveEventParser.Json, cancellationToken);
    }

    /// <summary>
    /// The rider's live stream until the server ends it. Without <paramref name="lastEventId"/>, the
    /// stream starts with the whole live session. Unknown event types are skipped.
    /// </summary>
    public async IAsyncEnumerable<LiveEvent> StreamAsync(Guid? riderId, string lastEventId, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using HttpResponseMessage response = await SendAsync($"{RiderPath(riderId)}/live", lastEventId, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        using System.IO.Stream body = await response.Content.ReadAsStreamAsync(cancellationToken);

        await foreach (SseItem<string> item in SseParser.Create(body).EnumerateAsync(cancellationToken))
        {
            LiveEvent liveEvent = LiveEventParser.Parse(item.EventType, item.Data);
            if (liveEvent is not null) yield return liveEvent;
        }
    }

    private static string RiderPath(Guid? riderId) => riderId is Guid id ? $"riders/{id}" : "me";

    private async Task<HttpResponseMessage> SendAsync(string path, string lastEventId, HttpCompletionOption completion, CancellationToken cancellationToken)
    {
        using HttpRequestMessage request = new(HttpMethod.Get, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await _tokens.GetAccessTokenAsync(cancellationToken));
        if (completion == HttpCompletionOption.ResponseHeadersRead)
        {
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("text/event-stream"));
        }
        if (!string.IsNullOrEmpty(lastEventId))
        {
            request.Headers.Add("Last-Event-ID", lastEventId);
        }

        HttpResponseMessage response = await _http.SendAsync(request, completion, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            HttpStatusCode status = response.StatusCode;
            response.Dispose();
            throw new LiveFeedException(status);
        }

        return response;
    }
}
