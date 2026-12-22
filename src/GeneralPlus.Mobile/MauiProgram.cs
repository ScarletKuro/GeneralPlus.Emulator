// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;
using GeneralPlus.Interface;
using Microsoft.AspNetCore.Components.WebView.Maui;
using Microsoft.Maui.LifecycleEvents;

namespace GeneralPlus.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        MauiAppBuilder builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();
        builder.Services.AddMauiBlazorWebView();
        builder.Services.AddSingleton<GameSurface>();
        builder.Services.AddSingleton<AndroidEmulatorHost>();
        builder.Services.AddSingleton<IEmulatorHost>(services => services.GetRequiredService<AndroidEmulatorHost>());
        builder.Services.AddSingleton<EmulatorClient>();
        builder.ConfigureMauiHandlers(handlers => handlers.AddHandler<GameView, GameViewHandler>());
        // The interface lies over the game surface: the WebView paints no background of its own.
        BlazorWebViewHandler.BlazorWebViewMapper.AppendToMapping("Transparent", (handler, _) =>
            handler.PlatformView.SetBackgroundColor(Android.Graphics.Color.Transparent));
        builder.ConfigureLifecycleEvents(events => events.AddAndroid(android => android
            .OnPause(_ => Host()?.EnterBackground())
            .OnResume(_ => Host()?.LeaveBackground())));
        return builder.Build();
    }

    private static AndroidEmulatorHost? Host()
    {
        return IPlatformApplication.Current?.Services.GetService<AndroidEmulatorHost>();
    }
}
