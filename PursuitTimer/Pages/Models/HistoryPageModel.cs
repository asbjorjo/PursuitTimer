using PursuitTimer.Helpers;

namespace PursuitTimer.Pages.Models;

public partial class HistoryPageModel : ObservableObject
{
    public const string SummaryRoute = "historysummary";

    [ObservableProperty]
    public partial IReadOnlyList<SessionSummary> Sessions { get; set; } = [];

    public void Load()
    {
        Sessions = SessionHistoryHelper.List();
    }

    public async Task Open(SessionSummary session)
    {
        await Shell.Current.GoToAsync($"{SummaryRoute}?id={Uri.EscapeDataString(session.Id)}");
    }

    public void Delete(SessionSummary session)
    {
        SessionHistoryHelper.Delete(session.Id);
        Load();
    }
}
