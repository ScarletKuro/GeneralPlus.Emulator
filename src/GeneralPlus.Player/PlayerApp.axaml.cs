// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace GeneralPlus.Player;

/// <summary>The desktop application.</summary>
public sealed class PlayerApp : Application
{
    /// <inheritdoc/>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <inheritdoc/>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            PlayerArguments arguments = PlayerArguments.Parse(desktop.Args ?? []);
            desktop.MainWindow = new MainWindow(arguments.DataDirectory, SdlAudioOutput.Open, arguments.Rom);
        }
        base.OnFrameworkInitializationCompleted();
    }
}
