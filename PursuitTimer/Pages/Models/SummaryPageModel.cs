using PursuitTimer.Helpers;

namespace PursuitTimer.Pages.Models;

public partial class SummaryPageModel : ObservableObject
{
    [ObservableProperty]
    public partial IEnumerable<TimingSplit> SplitTimes { get; set; }

    [ObservableProperty]
    public partial TimeSpan SumTimes { get; set; }

    [ObservableProperty]
    public partial bool IsPastSession { get; set; }

    [ObservableProperty]
    public partial DateTime SessionStart { get; set; }

    [ObservableProperty]
    public partial TimeSpan Target { get; set; }

    [ObservableProperty]
    public partial bool HasTarget { get; set; }

    public SummaryPageModel()
    {
    }

    /// <summary>
    /// Shows the archived session with the given id, or the live session when no id is given.
    /// </summary>
    public void Initialize(string sessionId = null)
    {
        TimingSession timingSession;

        if (string.IsNullOrEmpty(sessionId))
        {
            timingSession = WeakReferenceMessenger.Default.Send<TimingSessionRequestMessage>();
            IsPastSession = false;
        }
        else
        {
            // A session that is gone shows as empty rather than falling back to the live one.
            timingSession = SessionHistoryHelper.Load(sessionId) ?? new TimingSession();
            IsPastSession = true;
        }

        SessionStart = timingSession.StartTime.ToLocalTime();
        Target = timingSession.Target.Target;
        HasTarget = timingSession.HasTarget;
        SplitTimes = timingSession.Splits;
        SumTimes = SplitTimes.Select(x => x.Split).Sum();
    }
}
