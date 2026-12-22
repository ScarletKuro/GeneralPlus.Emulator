// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The real window and emulator, on a headless display.</summary>
public sealed class MainWindowTests : WindowTest
{
    [Fact]
    public Task AGameIsPlayedPausedAndResumedByTheNextWindow()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            Assert.True(window.Player.Idle);
            Assert.True(window.Player.CompiledCodeAvailable);
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal("Started.", window.Player.StatusText);
            Assert.True(window.Player.Playing);
            await Until(() => Audio.Playing);

            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.True(window.Player.Paused);
            Assert.True(window.Player.ShowResume);
            await Until(() => !Audio.Playing);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
            Assert.False(window.Player.Paused);
            window.Close();
            Assert.Single(Directory.GetFiles(Path.Combine(DataDirectory, "saves"), "*.sav"));

            window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.StartsWith("Resumed", window.Player.StatusText, StringComparison.Ordinal);
            window.Close();
        });
    }

    [Fact]
    public Task DialogsHoldTheGameAndGiveBackItsState()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            window.Player.ShowRestart();
            Assert.False(window.Player.DialogOpen);
            await window.Player.OpenRomAsync("game.bin", Rom());

            window.Player.ShowRestart();
            Assert.True(window.Player.RestartOpen);
            Assert.True(window.Player.Paused);
            Assert.False(window.Player.ShowResume);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.DialogOpen);
            Assert.False(window.Player.Paused);

            window.Player.ShowRestart();
            await window.Player.RestartAsync();
            Assert.False(window.Player.DialogOpen);
            Assert.StartsWith("Device restarted", window.Player.StatusText, StringComparison.Ordinal);
            window.Close();
        });
    }

    [Fact]
    public Task AChosenProfileIsRememberedForTheRom()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal("No matching profile", window.Player.Subtitle);
            window.Player.ShowProfiles();
            Assert.Equal("auto", window.Player.PendingProfile?.Id);
            Assert.False(window.Player.CanApplyProfile);
            ProfileChoice other = window.Player.ProfileChoices[^1];
            window.Profiles.SelectedItem = other;
            Assert.Equal(other, window.Player.PendingProfile);
            await window.Player.ApplyProfileAsync();
            Assert.Null(window.Player.ProfileError);
            Assert.False(window.Player.DialogOpen);
            Assert.Equal(other.Name, window.Player.Subtitle);
            window.Close();

            window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal(other.Name, window.Player.Subtitle);
            window.Close();
        });
    }

    [Fact]
    public Task ASecondWindowDoesNotTouchTheFirstOnesFiles()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow first = await OpenWindowAsync();
            var second = new MainWindow(new PlayerArguments(DataDirectory), () => null);
            second.Show();
            Assert.False(second.Player.Ready);
            Assert.StartsWith("GeneralPlus is already open", second.Player.StatusText, StringComparison.Ordinal);
            second.Close();
            await first.Player.OpenRomAsync("bad.bin", new byte[1000]);
            Assert.StartsWith("bad.bin could not be opened", first.Player.StatusText, StringComparison.Ordinal);
            first.Close();
        });
    }

    [Fact]
    public Task ThePictureIsShownCentredAndSharp()
    {
        return OnInterfaceThread(async () =>
        {
            var screen = new GameScreen();
            var window = new Window { Width = 300, Height = 200, Content = screen };
            window.Show();
            // Red, green, blue and white: a 2 by 2 picture fills 200 by 200 in the middle.
            screen.Present([0xFFFF0000, 0xFF00FF00, 0xFF0000FF, 0xFFFFFFFF], 2, 2);
            await Task.Delay(50);
            WriteableBitmap? frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            Assert.Equal(0xFFFF0000, Pixel(frame, 148, 98));
            Assert.Equal(0xFF00FF00, Pixel(frame, 151, 98));
            Assert.Equal(0xFF0000FF, Pixel(frame, 51, 198));
            Assert.Equal(0xFFFFFFFF, Pixel(frame, 248, 101));
            Assert.NotEqual(0xFFFF0000, Pixel(frame, 48, 50));
            window.Close();
        });
    }

    private static unsafe uint Pixel(WriteableBitmap picture, int x, int y)
    {
        using var pixels = picture.Lock();
        uint value = *(uint*)(pixels.Address + y * pixels.RowBytes + x * 4);
        return pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? value
            : value & 0xFF00FF00 | (value & 0xFF) << 16 | value >> 16 & 0xFF;
    }
}
