// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>
/// Every button and text of each screen fits its window, large and at the smallest size.
/// GENERALPLUS_SCREENSHOTS names a folder for pictures of the screens; GENERALPLUS_ROM a game to show.
/// </summary>
public sealed class WindowLayoutTests : WindowTest
{
    [Theory]
    [InlineData(960, 820)]
    [InlineData(640, 560)]
    public Task ScreensFitTheWindow(int width, int height)
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            window.Width = width;
            window.Height = height;
            await CheckAsync(window, "idle");
            string? game = Environment.GetEnvironmentVariable("GENERALPLUS_ROM");
            await window.Player.OpenRomAsync("game.bin", game is null ? Rom() : await File.ReadAllBytesAsync(game));
            window.Player.ShowPerformance = true;
            await Task.Delay(game is null ? 100 : 5000);
            await CheckAsync(window, "playing");

            // An import adds the last line the menu can have.
            string save = Path.Combine(DataDirectory, "saves", "game.sav");
            window.Player.Client.Save();
            await Until(() => File.Exists(save));
            await window.Player.ImportSaveAsync("game.sav", await File.ReadAllBytesAsync(save));
            Assert.True(window.Player.HasPreviousSave);
            await CheckAsync(window, "imported");
            window.Options.Flyout?.ShowAt(window.Options);
            await CheckAsync(window, "menu");
            window.Options.Flyout?.Hide();
            window.Player.ShowProfiles();
            await CheckAsync(window, "profiles");
            window.Player.CloseDialog();
            window.Player.ShowRestart();
            await CheckAsync(window, "restart");
            window.Player.CloseDialog();
            window.Player.ShowKeys();
            window.Player.ChooseKeyFor("KeyX");
            await CheckAsync(window, "keys");
            window.Player.CloseDialog();
            window.Player.ShowHelp();
            await CheckAsync(window, "help");
            window.Player.CloseDialog();
            window.Player.TogglePaused();
            await CheckAsync(window, "paused");
            window.Player.TogglePaused();

            window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
            Assert.True(window.Player.Fullscreen);
            Assert.False(window.Player.ToolbarVisible);
            await CheckAsync(window, "fullscreen");
            window.Player.ToggleToolbar();
            await CheckAsync(window, "fullscreen-toolbar");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.Fullscreen);
            window.Close();
        });
    }

    private static async Task CheckAsync(MainWindow window, string screen)
    {
        await Task.Delay(50);
        using WriteableBitmap? picture = window.CaptureRenderedFrame();
        Assert.NotNull(picture);
        if (Environment.GetEnvironmentVariable("GENERALPLUS_SCREENSHOTS") is { } directory)
        {
            Directory.CreateDirectory(directory);
            picture.Save(Path.Combine(directory, $"{window.Width:F0}x{window.Height:F0}-{screen}.png"), new PngBitmapEncoderOptions());
        }
        var page = new Rect(window.ClientSize);
        foreach (Control control in window.GetVisualDescendants().OfType<Control>()
            .Where(control => control is Button or TextBlock && control.IsEffectivelyVisible))
        {
            // What a list or menu can scroll to need not be in view.
            if (control.FindAncestorOfType<ScrollViewer>() is not null)
            {
                continue;
            }
            Rect bounds = new Rect(control.Bounds.Size).TransformToAABB(control.TransformToVisual(window) ?? default);
            Assert.True(page.Inflate(0.5).Contains(bounds),
                $"{screen}: {control.Name ?? (control as TextBlock)?.Text ?? control.GetType().Name} at {bounds} leaves {page}.");
        }
    }
}
