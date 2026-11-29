using PursuitTimer.Helpers;

namespace PursuitTimer.Pages.Models;

public partial class TimingPageModel : ObservableRecipient, IRecipient<TimingTargetChangedMessage>, IRecipient<TabReselectedMessage>, IRecipient<TimingSessionRequestMessage>, IRecipient<SettingsChangedMessage>
{
    private const string TimingSplitFormat = "ss'.'ff";
    private const double NominalWidth = 860;
    private const double NominalFontSize = 260;
    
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

        if (_session.IsRunning && _session.Splits.Count > 0 && !_settings.Monochrome)
        {
            splittextcolor = ColorHelper.ReadableTextColor(TimingColor);
        }

        return splittextcolor;
    }

    private Color Timingcolor()
    {
        if (!_settings.Monochrome && _session.IsRunning && _session.HasSplits)
        {
            TimingSplit lastsplit = _session.Splits.Last();

            if (_session.HasTarget)
            {
                // Measure against the session's current target rather than the stored
                // DeltaTarget, so a target changed mid-session re-colors the last split.
                TimeSpan deltaTarget = lastsplit.Split - _session.Target.Target;

                if (deltaTarget > _session.Target.ToleranceOver)
                {
                    return _settings.Above;
                }
                else if (_session.Target.ToleranceUnder == TimeSpan.Zero || deltaTarget > TimeSpan.Zero - _session.Target.ToleranceUnder)
                {
                    return _settings.Within;
                }
                else
                {
                    return _settings.Below;
                }
            }
            else
            {
                return lastsplit.DeltaPrevious > TimeSpan.Zero ? _settings.Above : _settings.Within;
            }
        }
        else
        {
            return Colors.Transparent;
        }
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

    internal void Size(double width, double height)
    {
        var FontScaleFactor = width / NominalWidth;

        var newfontsize = NominalFontSize * FontScaleFactor;

        if (DeviceInfo.Platform == DevicePlatform.iOS && DeviceDisplay.Current.MainDisplayInfo.Orientation == DisplayOrientation.Landscape)
        {
            newfontsize = newfontsize * 0.9;
        }

        TextSize = newfontsize;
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
