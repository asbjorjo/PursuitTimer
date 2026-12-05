using Android.App;
using Android.Content;
using Android.Content.PM;

namespace PursuitTimer;

/// <summary>
/// Receives the VeloTime sign-in answer at me.veloti.pursuittimer://auth and hands it to
/// WebAuthenticator.
/// </summary>
[Activity(NoHistory = true, LaunchMode = LaunchMode.SingleTop, Exported = true)]
[IntentFilter(
    new[] { Intent.ActionView },
    Categories = new[] { Intent.CategoryDefault, Intent.CategoryBrowsable },
    DataScheme = Helpers.LiveHelper.CallbackScheme,
    DataHost = "auth")]
public class WebAuthenticationCallbackActivity : Microsoft.Maui.Authentication.WebAuthenticatorCallbackActivity
{
}
