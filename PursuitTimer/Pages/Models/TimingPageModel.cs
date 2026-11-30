using PursuitTimer.Helpers;

namespace PursuitTimer.Pages.Models;

public partial class TimingPageModel : ObservableRecipient, IRecipient<TimingTargetChangedMessage>, IRecipient<TabReselectedMessage>, IRecipient<TimingSessionRequestMessage>, IRecipient<SettingsChangedMessage>
{
    private const string TimingSplitFormat = "ss'.'ff";
    
    // Rough size of the timing text at a font size, used only until the real text is measured.
    private const double EstimatedFontSize = 100;
    private const double EstimatedTextWidth = 330;
    private const double EstimatedTextHeight = 140;

    private TimingSession _session = new();
    private TimingSettings _settings = TimingSettings.Default;

    [ObservableProperty]
    public partial Color TextColor {  get; set; } = Application.Current?.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black;

    [ObservableProperty]
    public partial double TextSize {  get; set; }

    [ObservableProperty]
    public partial Color TimingColor { get; set; } = Colors.Transparent;

    [ObservableProperty]
    public partial string TimingText { get; set; } = AppResources.Start;

    public TimingPageModel()
    {
        IsActive = true;
    }

    public void InitSession()
    {
        _session = TimingSessionHelper.GetTimingSession();
        _settings = SettingsHelper.GetTimingSettings();
        SessionHistoryHelper.Prune(SettingsHelper.GetHistoryCutoff());

        UpdateState();
    }

    private Color Textcolor()
    {
        var splittextcolor = Application.Current.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black;

        if (SplitColorHelper.ShowsSplitColor(_session, _settings))
        {
            splittextcolor = ColorHelper.ReadableTextColor(TimingColor);
        }

        return splittextcolor;
    }

    private Color Timingcolor()
    {
        return SplitColorHelper.Background(_session, _settings);
    }

    private void UpdateState()
    {
        if (!_session.IsRunning)
        {
            TimingText = AppResources.Start;
        }
        else
        {
            TimingText = _session.HasSplits ? _session.Splits.Last().Split.ToString(TimingSplitFormat) : AppResources.Split;
        }

        TimingColor = Timingcolor();
        TextColor = Textcolor();

        TimingState state = new TimingState(_session.IsRunning);

        Messenger.Send(new TimingStateChangedMessage(state));
    }

    /// <summary>
    /// Every text the timing display can show, so one font size can fit them all
    /// and the text keeps its size from split to split.
    /// </summary>
    internal IReadOnlyList<string> SizingSamples => TextFitHelper.TimingSamples(AppResources.Start, AppResources.Split);

    /// <summary>
    /// Sizes the text to fill the area, given the size of the largest sample text at a reference font size.
    /// </summary>
    internal void FitText(double width, double height, Size textSize, double referenceFontSize)
    {
        double fontsize = TextFitHelper.FontSize(textSize.Width, textSize.Height, referenceFontSize, width, height);

        if (fontsize <= 0)
        {
            // Not measured yet: a rough estimate from the width until it is.
            fontsize = TextFitHelper.FontSize(EstimatedTextWidth, EstimatedTextHeight, EstimatedFontSize, width, height);
        }

        if (fontsize > 0)
        {
            TextSize = fontsize;
        }
    }

    [RelayCommand]
    public void Split()
    {
        _session.AddSplit();

        UpdateState();

        TimingSessionHelper.SaveTimingSession(_session);
    }

    public void Receive(TimingTargetChangedMessage message)
    {
        // Keep the running session: the new target applies from now on.
        _session.ChangeTarget(message.Value);
        TimingSessionHelper.SaveTimingSession(_session);

        UpdateState();
    }

    internal void Appearing()
    {
        DeviceDisplay.Current.KeepScreenOn = true;
        Messenger.Send(new TimingVisibilityChangedMessage(true));
    }

    internal void Disappearing()
    {
        if (!_session.IsRunning) DeviceDisplay.Current.KeepScreenOn = false;

        Messenger.Send(new TimingVisibilityChangedMessage(false));
    }

    public void Receive(TabReselectedMessage message)
    {
        string target = message.Value;
        if (target == "//PursuitTimer/Timing")
        {
            _session = TimingSessionHelper.ResetTimingSession();
            UpdateState();
        }
    }

    public void Receive(TimingSessionRequestMessage message)
    {
        message.Reply(_session);
    }

    public void Receive(SettingsChangedMessage message)
    {
        _settings = message.Value;

        UpdateState();
    }
}
