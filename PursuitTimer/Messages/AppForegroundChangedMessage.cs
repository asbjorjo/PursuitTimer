using CommunityToolkit.Mvvm.Messaging.Messages;

namespace PursuitTimer.Messages;

/// <summary>The app came to the foreground (true) or went to the background (false).</summary>
public class AppForegroundChangedMessage : ValueChangedMessage<bool>
{
    public AppForegroundChangedMessage(bool foreground) : base(foreground)
    {
    }
}
