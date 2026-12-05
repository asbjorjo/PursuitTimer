using System.Threading;
using PursuitTimer.Helpers;
using PursuitTimer.Live;

namespace PursuitTimer.Pages.Models;

public partial class TimingPageModel : ObservableRecipient, IRecipient<TimingTargetChangedMessage>, IRecipient<TabReselectedMessage>, IRecipient<TimingSessionRequestMessage>, IRecipient<SettingsChangedMessage>,
    IRecipient<LiveSettingsChangedMessage>, IRecipient<AppForegroundChangedMessage>
{
    private const string TimingSplitFormat = "ss'.'ff";
    
    // Rough size of the timing text at a font size, used only until the real text is measured.
    private const double EstimatedFontSize = 100;
    private const double EstimatedTextWidth = 330;
    private const double EstimatedTextHeight = 140;

    private TimingSession _session = new();
    private TimingSettings _settings = TimingSettings.Default;
    private LiveSettings _live = LiveSettings.Default;
    private CancellationTokenSource _liveRun;
    private bool _liveResume;
    private LiveIntermediate _intermediate;

    [ObservableProperty]
    public partial Color TextColor {  get; set; } = Application.Current?.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black;

    [ObservableProperty]
    public partial double TextSize {  get; set; }

    [ObservableProperty]
    public partial Color TimingColor { get; set; } = Colors.Transparent;

    [ObservableProperty]
    public partial string TimingText { get; set; } = AppResources.Start;

    /// <summary>Live timing is on: splits come from VeloTime, not from taps.</summary>
    [ObservableProperty]
    public partial bool IsLive { get; set; }

    /// <summary>The live connection, such as "Live" or "Reconnecting".</summary>
    [ObservableProperty]
    public partial string LiveStatusText { get; set; } = string.Empty;

    public TimingPageModel()
    {
        IsActive = true;
        LiveHelper.Store.Changed += OnEntitlementsChanged;
    }

    /// <summary>A subscription bought or restored starts live timing that was waiting for it.</summary>
    private void OnEntitlementsChanged(object sender, EventArgs e) => MainThread.BeginInvokeOnMainThread(() =>
    {
        if (IsLive && _liveRun is null && LiveHelper.Allows(_live)) StartLive();
    });

    public void InitSession()
    {
        _session = TimingSessionHelper.GetTimingSession();
        _settings = SettingsHelper.GetTimingSettings();
        _live = LiveHelper.GetSettings();
        IsLive = _live.Enabled;
        // The store's entitlements arrive a moment after start; live timing starts once they do.
        if (IsLive) _ = LiveHelper.Store.RefreshAsync(default);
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
            TimingText = IsLive ? AppResources.LiveWaiting : AppResources.Start;
        }
        else
        {
            TimingText = _session.HasSplits ? _session.Splits.Last().Split.ToString(TimingSplitFormat) : AppResources.Split;
        }

        TimingColor = Timingcolor();
        TextColor = Textcolor();

        // Live, past a point that doesn't trigger laps: the time since the lap began, uncoloured.
        if (IsLive && _intermediate is not null)
        {
            TimingText = _intermediate.SinceLap.ToString(TimingSplitFormat);
            TimingColor = Colors.Transparent;
            TextColor = Application.Current.RequestedTheme == AppTheme.Dark ? Colors.White : Colors.Black;
        }

        // In live mode nothing runs on the phone: the other tabs stay open.
        TimingState state = new TimingState(_session.IsRunning && !IsLive);

        Messenger.Send(new TimingStateChangedMessage(state));
    }

    /// <summary>
    /// Every text the timing display can show, so one font size can fit them all
    /// and the text keeps its size from split to split.
    /// </summary>
    internal IReadOnlyList<string> SizingSamples => IsLive
        ? TextFitHelper.TimingSamples(AppResources.LiveWaiting, null)
        : TextFitHelper.TimingSamples(AppResources.Start, AppResources.Split);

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
        if (IsLive) return;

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
        StartLive();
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
        if (target == "//PursuitTimer/Timing" && !IsLive)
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

    public void Receive(LiveSettingsChangedMessage message)
    {
        bool wasLive = _live.Enabled;
        StopLive();
        _live = message.Value;
        IsLive = _live.Enabled;
        _liveResume = false;
        _intermediate = null;

        // Switching between live and tapped timing keeps the session so far in history.
        if (wasLive != IsLive)
        {
            _session = TimingSessionHelper.ResetTimingSession();
        }

        UpdateState();
        StartLive();
    }

    public void Receive(AppForegroundChangedMessage message)
    {
        if (message.Value) StartLive(resume: true);
        else StopLive();
    }

    /// <summary>
    /// Follows the live rider while live timing is on; does nothing when it already runs. Only
    /// passings from now on show, unless it resumes the run since the app or live timing started.
    /// </summary>
    private void StartLive(bool resume = false)
    {
        if (!IsLive || _liveRun is not null) return;

        resume |= _liveResume;
        _liveResume = true;
        if (!resume && _session.IsRunning)
        {
            // A fresh start shows nothing from before it: keep the earlier session in history.
            _session = TimingSessionHelper.ResetTimingSession();
            _intermediate = null;
            UpdateState();
        }

        CancellationTokenSource run = new();
        _liveRun = run;
        LiveHelper.Timing.Updated += OnLiveUpdated;
        SetLiveStatus(LiveFeedStatus.Connecting);

        LiveSettings settings = _live;
        _ = Task.Run(async () =>
        {
            LiveFeedStatus end;
            try
            {
                end = await LiveHelper.Timing.RunAsync(settings, TimingTargetHelper.GetTimingTarget, resume, run.Token);
            }
            catch (Exception e)
            {
                System.Diagnostics.Debug.WriteLine($"Live timing stopped: {e}");
                end = LiveFeedStatus.Stopped;
            }

            MainThread.BeginInvokeOnMainThread(() =>
            {
                if (_liveRun != run) return;
                LiveHelper.Timing.Updated -= OnLiveUpdated;
                _liveRun = null;
                SetLiveStatus(end);
            });
        });
    }

    private void StopLive()
    {
        if (_liveRun is null) return;

        LiveHelper.Timing.Updated -= OnLiveUpdated;
        _liveRun.Cancel();
        _liveRun.Dispose();
        _liveRun = null;
        SetLiveStatus(LiveFeedStatus.Stopped);
    }

    private void OnLiveUpdated(object sender, LiveTimingUpdate update)
    {
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (_liveRun is null) return;

            if (update.NewSession)
            {
                // The saved file still holds the previous session: move it to history.
                TimingSessionHelper.ResetTimingSession();
            }

            _session = update.Session;
            _intermediate = update.Intermediate;
            TimingSessionHelper.SaveTimingSession(_session);
            SetLiveStatus(update.Status);
            UpdateState();
        });
    }

    private void SetLiveStatus(LiveFeedStatus status)
    {
        LiveStatusText = !IsLive ? string.Empty : status switch
        {
            LiveFeedStatus.Connected => AppResources.LiveConnected,
            LiveFeedStatus.Connecting => AppResources.LiveConnecting,
            LiveFeedStatus.Reconnecting => AppResources.LiveReconnecting,
            LiveFeedStatus.SignInNeeded => AppResources.LiveSignInNeeded,
            LiveFeedStatus.NotAllowed => AppResources.LiveNotAllowed,
            LiveFeedStatus.SubscriptionNeeded => AppResources.LiveSubscriptionNeeded,
            _ => AppResources.LiveStopped,
        };
    }
}
