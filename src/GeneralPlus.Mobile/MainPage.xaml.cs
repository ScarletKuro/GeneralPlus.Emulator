// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;
using Microsoft.JSInterop;

namespace GeneralPlus.Mobile;

/// <summary>The page with the interface over the game surface.</summary>
public sealed partial class MainPage : ContentPage
{
    public MainPage()
    {
        InitializeComponent();
        if (IPlatformApplication.Current?.Services.GetService<AndroidEmulatorHost>() is { } host)
        {
            host.Page = PageScriptsAsync;
        }
    }

    // The scripts' runtime belongs to the WebView, whose services only it can reach.
    private async Task<IJSRuntime> PageScriptsAsync()
    {
        IJSRuntime? scripts = null;
        bool ready = await Interface.TryDispatchAsync(services => scripts = services.GetRequiredService<IJSRuntime>());
        return ready && scripts is not null ? scripts : throw new EmulatorHostException("The page is not ready for a link yet.");
    }
}
