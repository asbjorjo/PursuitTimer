using CommunityToolkit.Maui;
using MauiIcons.Fluent;
using MauiIcons.Fluent.Filled;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Maui.Controls.Hosting;

namespace PursuitTimer;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .UseMauiCommunityToolkit()
            .UseFluentMauiIcons()
            .UseFluentFilledMauiIcons()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
                fonts.AddFont("B612Mono-Regular.ttf", "B612Mono");
            });

#if DEBUG
		builder.Logging.AddDebug();
#endif

        // Live timing subscriptions, in builds given RevenueCat's key for their store.
        string revenueCatKey = Helpers.LiveHelper.RevenueCatKey;
        if (!string.IsNullOrEmpty(revenueCatKey))
        {
            builder.UseRevenueCat(o => o
                .WithAndroidApiKey(revenueCatKey)
                .WithAppleApiKey(revenueCatKey)
                .WithAutomaticDeviceIdentifierCollectionEnabled(false)
#if DEBUG
                .WithDebug(true)
#endif
                );
        }

        builder.AddPageModels();

        builder.ConfigureMauiHandlers(handlers =>
        {
#if ANDROID
            handlers.AddHandler(typeof(Shell), typeof(Platforms.Android.AndroidShellRenderer));
#endif
        });

        MauiApp app = builder.Build();
        if (!string.IsNullOrEmpty(revenueCatKey))
        {
            // Handed over here rather than looked up later, so the store never misses it.
            Helpers.LiveHelper.RevenueCat = app.Services.GetService<Plugin.RevenueCat.IRevenueCatManager>();
        }
        return app;
    }
}

public static class PageModelsExtension
{
    public static MauiAppBuilder AddPageModels(this MauiAppBuilder builder) 
    {
        builder.Services.AddSingleton<TimingPageModel>();

        return builder;
    }
}