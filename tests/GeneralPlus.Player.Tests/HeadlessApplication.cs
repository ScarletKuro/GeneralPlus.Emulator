// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Headless;

namespace GeneralPlus.Player.Tests;

/// <summary>The application without a display, drawn for real so that tests can look at pictures.</summary>
internal static class HeadlessApplication
{
    public static AppBuilder BuildAvaloniaApp()
    {
        return AppBuilder.Configure<PlayerApp>().UseSkia().UseHarfBuzz().WithInterFont()
            .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false, OverlayPopups = true });
    }
}
