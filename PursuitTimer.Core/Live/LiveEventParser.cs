using System.Text.Json;

namespace PursuitTimer.Live;

/// <summary>
/// Turns the type and data of one Server-Sent Event from the live stream into a <see cref="LiveEvent"/>.
/// </summary>
public static class LiveEventParser
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private sealed record SessionState(Guid RiderId, LiveSessionSummary Session);

    /// <summary>
    /// The event, or null for an event type this app doesn't know, so new server events are skipped.
    /// </summary>
    /// <exception cref="JsonException">The data is not valid JSON for the event type.</exception>
    public static LiveEvent Parse(string eventType, string data)
    {
        switch (eventType)
        {
            case "session":
                SessionState state = Deserialize<SessionState>(data);
                return new LiveSessionChanged(state.RiderId, state.Session);
            case "sample":
                return new LiveSampleReceived(Deserialize<LiveSample>(data));
            case "entry":
                return new LiveEntryReceived(Deserialize<LiveEntry>(data));
            case "revised":
                LiveRevised revised = Deserialize<LiveRevised>(data);
                return revised with
                {
                    RemovedSampleIds = revised.RemovedSampleIds ?? [],
                    RemovedEntryIds = revised.RemovedEntryIds ?? [],
                };
            case "heartbeat":
                return new LiveHeartbeat();
            default:
                return null;
        }
    }

    private static T Deserialize<T>(string data)
    {
        return JsonSerializer.Deserialize<T>(data, Json) ?? throw new JsonException($"Empty {typeof(T).Name} event.");
    }
}
