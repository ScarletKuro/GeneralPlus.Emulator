// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;

namespace GeneralPlus.Player;

/// <summary>Starts the desktop application; see <see cref="PlayerArguments"/>.</summary>
internal static class Program
{
    [STAThread]
    public static int Main(string[] arguments)
    {
        // Without a sound device games still run, silently.
        SdlAudioOutput.Initialize();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(arguments);
    }

    /// <summary>The application's configuration, also used by design tools.</summary>
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<PlayerApp>().UsePlatformDetect().WithInterFont().LogToTrace();
    }
}
