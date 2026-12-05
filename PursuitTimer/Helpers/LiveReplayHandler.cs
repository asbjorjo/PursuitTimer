#if DEBUG
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using PursuitTimer.Live;

namespace PursuitTimer.Helpers;

/// <summary>
/// Stands in for VeloTime in Debug builds when <see cref="LiveHelper.ReplayFile"/> exists, so
/// live mode can be tried and UI tested without an account or a ride. The file is JSON:
/// <c>{ "stream": "&lt;Server-Sent Events text&gt;", "points": { "&lt;id&gt;": "Green line" },
/// "riders": [ { "userId": "…", "profileName": "…", "isPublic": true } ], "latest": "2026-12-01T18:00:00Z" }</c>.
/// The stream is sent, then held open as a real one is. The points, in their order, are also the
/// facility's one layout. <c>latest</c>, the newest passing before
/// live timing starts, is optional: without it the rider isn't riding yet when it starts.
/// </summary>
internal sealed class LiveReplayHandler : HttpMessageHandler
{
    private sealed record Replay(string Stream, Dictionary<Guid, string> Points, List<CoachedRider> Riders, DateTimeOffset? Latest);

    private readonly Replay _replay;

    /// <summary>The one facility listed; every facility has the replay's layout.</summary>
    private static readonly Guid ReplayFacility = Guid.Parse("fa010000-0000-0000-0000-000000000001");

    public LiveReplayHandler(string json)
    {
        _replay = JsonSerializer.Deserialize<Replay>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? new Replay(string.Empty, [], [], null);
    }

    /// <summary>Signed in as a test rider, with a token that never needs refreshing.</summary>
    public static ITokenStore Tokens { get; } = new ReplayTokens();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string path = request.RequestUri?.AbsolutePath ?? string.Empty;

        if (path.EndsWith("/live/session", StringComparison.Ordinal))
        {
            return _replay.Latest is null
                ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.NoContent))
                : Json(new { session = (object)null, samples = Array.Empty<object>(), entries = Array.Empty<object>(), latest = _replay.Latest });
        }

        if (path.EndsWith("/live", StringComparison.Ordinal))
        {
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StreamContent(new HeldOpenStream(Encoding.UTF8.GetBytes(_replay.Stream ?? string.Empty))),
            });
        }

        if (path.EndsWith("/me/coached-riders", StringComparison.Ordinal))
        {
            return Json(_replay.Riders ?? []);
        }

        if (path.EndsWith("/facilities/facility", StringComparison.Ordinal))
        {
            return Json(new[] { new { id = ReplayFacility, name = "Replay velodrome" } });
        }

        if (path.Contains("/facility/", StringComparison.Ordinal) && path.EndsWith("/layouts", StringComparison.Ordinal))
        {
            // One layout through the points in the order the file lists them.
            List<object> points = [.. (_replay.Points ?? []).Select(x => new { id = x.Key, name = x.Value })];
            return Json(new[]
            {
                new
                {
                    inUse = true,
                    segments = points.Zip(points.Skip(1).Append(points.FirstOrDefault()), (start, end) => new { start, end })
                        .Select((x, i) => new { order = i, x.start, x.end }).ToList(),
                },
            });
        }

        int point = path.IndexOf("/coursepoint/", StringComparison.Ordinal);
        if (point >= 0 && Guid.TryParse(path[(point + "/coursepoint/".Length)..], out Guid id)
            && _replay.Points?.TryGetValue(id, out string name) == true)
        {
            return Json(new { id, name });
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static Task<HttpResponseMessage> Json(object value) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
    {
        Content = new StringContent(JsonSerializer.Serialize(value, new JsonSerializerOptions(JsonSerializerDefaults.Web)), Encoding.UTF8, "application/json"),
    });

    private sealed class ReplayTokens : ITokenStore
    {
        private string _value = JsonSerializer.Serialize(new VeloTimeTokens(
            "replay", "replay", DateTimeOffset.MaxValue.AddDays(-1), Guid.Parse("00000000-0000-0000-0000-00000000000a"), "Replay rider"));

        public Task<string> ReadAsync() => Task.FromResult(_value);

        public Task WriteAsync(string value)
        {
            _value = value;
            return Task.CompletedTask;
        }

        public void Clear() => _value = null;
    }

    /// <summary>Reads out its bytes, then waits until cancelled, like a live stream between events.</summary>
    private sealed class HeldOpenStream(byte[] data) : System.IO.Stream
    {
        private int _position;

        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => _position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, System.IO.SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) =>
            ReadAsync(buffer, offset, count, CancellationToken.None).GetAwaiter().GetResult();

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
            ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (_position < data.Length)
            {
                int count = Math.Min(buffer.Length, data.Length - _position);
                data.AsMemory(_position, count).CopyTo(buffer);
                _position += count;
                return count;
            }

            await Task.Delay(Timeout.Infinite, cancellationToken);
            return 0;
        }
    }
}
#endif
