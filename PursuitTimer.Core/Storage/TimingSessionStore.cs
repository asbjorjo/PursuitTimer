using System.IO;
using System.Text.Json;

namespace PursuitTimer.Storage;

/// <summary>
/// Keeps the live session in one JSON file, and moves it into history on reset.
/// </summary>
public class TimingSessionStore
{
    private readonly string _fileName;
    private readonly SessionHistoryStore _history;
    private readonly TimingTargetStore _targets;
    private readonly SettingsStore _settings;

    public TimingSessionStore(string fileName, SessionHistoryStore history, TimingTargetStore targets, SettingsStore settings)
    {
        _fileName = fileName;
        _history = history;
        _targets = targets;
        _settings = settings;
    }

    public TimingSession GetTimingSession()
    {
        if (File.Exists(_fileName))
        {
            var sessionData = File.ReadAllText(_fileName);
            try
            {
#nullable enable
                TimingSession? _session = JsonSerializer.Deserialize<TimingSession>(sessionData);
#nullable disable
                if (_session != null) return _session;
            }
            catch (JsonException)
            {
                File.Delete(_fileName);
            }
        }

        return new() { Target = _targets.GetTimingTarget() };
    }

    public void SaveTimingSession(TimingSession value)
    {
        var serializedSession = JsonSerializer.Serialize(value);
        File.WriteAllText(_fileName, serializedSession);
    }

    public TimingSession ResetTimingSession()
    {
        // Move the live file into history before a new one is written, so a
        // crash between the two steps loses nothing.
        _history.Archive(GetTimingSession(), _fileName);
        _history.Prune(_settings.GetHistoryCutoff());

        TimingSession session = new() { Target = _targets.GetTimingTarget() };

        SaveTimingSession(session);

        return session;
    }
}
