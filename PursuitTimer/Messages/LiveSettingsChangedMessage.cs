using CommunityToolkit.Mvvm.Messaging.Messages;
using PursuitTimer.Live;

namespace PursuitTimer.Messages;

/// <summary>Live timing was turned on or off, or follows another rider or split choice.</summary>
public class LiveSettingsChangedMessage : ValueChangedMessage<LiveSettings>
{
    public LiveSettingsChangedMessage(LiveSettings settings) : base(settings)
    {
    }
}
