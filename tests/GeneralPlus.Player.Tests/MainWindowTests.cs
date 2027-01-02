// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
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

    // The first is still being read, or still being hashed, when the second is asked for.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheGameAskedForLastIsTheOneThatRuns(bool reading)
    {
        return OnInterfaceThread(async () =>
        {
            byte[] large = new byte[0x2000000];
            Array.Fill(large, byte.MaxValue);
            Rom().CopyTo(large, 0);
            var file = new TaskCompletionSource<byte[]?>();
            MainWindow window = await OpenWindowAsync();

            Task first = window.Player.OpenRomAsync("first.bin", () => file.Task);
            if (!reading)
            {
                file.SetResult(large);
            }
            Task second = window.Player.OpenRomAsync("second.bin", Rom());
            await second;
            file.TrySetResult(large);
            await first;

            Assert.Equal("Started.", window.Player.StatusText);
            window.Close();
            Assert.Equal("second.sav", Path.GetFileName(Assert.Single(Directory.GetFiles(Path.Combine(DataDirectory, "saves"), "*.sav"))));
        });
    }

    [Fact]
    public Task AGameThatCannotBeSavedKeepsTheWindowOpenUntilThePlayerDecides()
    {
        return OnInterfaceThread(async () =>
        {
            byte[] other = Rom();
            other[^1] = 0;
            string save = Path.Combine(DataDirectory, "saves", "game.sav");
            bool closed = false;
            MainWindow window = await OpenWindowAsync();
            window.Closed += (_, _) => closed = true;
            await window.Player.OpenRomAsync("game.bin", Rom());
            // A directory in the save file's place makes writing it fail.
            Directory.CreateDirectory(save);

            window.Close();
            Assert.False(closed);
            Assert.True(window.Player.UnsavedOpen);
            Assert.True(window.Player.Paused);
            await Until(() => window.Player.UnsavedReason?.StartsWith("Saving failed", StringComparison.Ordinal) == true);
            await CaptureAsync(window, "unsaved");
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.DialogOpen);
            Assert.False(window.Player.Paused);

            await window.Player.OpenRomAsync("other.bin", other);
            Assert.True(window.Player.UnsavedOpen);
            await window.Player.RetryUnsavedAsync();
            Assert.True(window.Player.UnsavedOpen);
            await window.Player.DiscardUnsavedAsync();
            Assert.False(window.Player.DialogOpen);
            Assert.Equal("Started.", window.Player.StatusText);

            // Back in the first game, closing works once saving does.
            Directory.Delete(save);
            await window.Player.OpenRomAsync("game.bin", Rom());
            Directory.CreateDirectory(save);
            window.Close();
            Assert.False(closed);
            Directory.Delete(save);
            await window.Player.RetryUnsavedAsync();
            Assert.True(closed);
            Assert.True(File.Exists(save));
        });
    }

    [Fact]
    public Task AnUnsavedGameCanBeGivenUpOnClosing()
    {
        return OnInterfaceThread(async () =>
        {
            bool closed = false;
            MainWindow window = await OpenWindowAsync();
            window.Closed += (_, _) => closed = true;
            await window.Player.OpenRomAsync("game.bin", Rom());
            Directory.CreateDirectory(Path.Combine(DataDirectory, "saves", "game.sav"));
            window.Close();
            Assert.False(closed);
            await window.Player.DiscardUnsavedAsync();
            Assert.True(closed);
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
            ProfileItem other = window.Player.ProfileItems[^1];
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
    public Task AnImportedProfileIsChosenKeptAndRemoved()
    {
        return OnInterfaceThread(async () =>
        {
            byte[] json = System.Text.Encoding.UTF8.GetBytes(
                "{\"id\":\"mine\",\"name\":\"Mine\",\"buttons\":{\"A\":[{\"port\":\"B\",\"bit\":0,\"activeLow\":true}]}}");
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            window.Player.ShowProfiles();
            await window.Player.ImportProfileAsync("bad.json", [(byte)'{']);
            Assert.StartsWith("bad.json was not imported: ", window.Player.ProfileError, StringComparison.Ordinal);
            await window.Player.ImportProfileAsync("mine.json", json);
            Assert.Null(window.Player.ProfileError);
            Assert.True(window.Player.PendingProfile?.Imported);
            Assert.Equal(window.Player.PendingProfile, window.Profiles.SelectedItem);
            await CaptureAsync(window, "profiles");
            await window.Player.ApplyProfileAsync();
            Assert.Equal("Mine", window.Player.Subtitle);
            window.Close();

            window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal("Mine", window.Player.Subtitle);
            window.Player.ShowProfiles();
            ProfileItem mine = window.Player.ProfileItems[1];
            Assert.False(mine.CanRemove);
            window.Player.PendingProfile = window.Player.ProfileItems[0];
            await window.Player.ApplyProfileAsync();
            window.Player.ShowProfiles();
            Assert.True(window.Player.ProfileItems[1].CanRemove);
            await window.Player.RemoveProfileAsync(mine.Id);
            Assert.DoesNotContain(window.Player.ProfileItems, item => item.Imported);
            window.Close();
        });
    }

    [Fact]
    public Task AStandInProfileGivesWayOnceTheRomHasItsOwn()
    {
        return OnInterfaceThread(async () =>
        {
            const string buttons = "\"buttons\":{\"A\":[{\"port\":\"B\",\"bit\":0,\"activeLow\":true}]}";
            string profiles = Path.Combine(DataDirectory, "profiles");
            string family = Path.Combine(profiles, "gpl951xx");
            Directory.CreateDirectory(family);
            File.WriteAllText(Path.Combine(family, "first.json"), $"{{\"id\":\"first\",\"name\":\"First\",\"isDefault\":true,{buttons}}}");
            File.WriteAllText(Path.Combine(family, "standin.json"), $"{{\"id\":\"standin\",\"name\":\"Stand-in\",{buttons}}}");
            MainWindow window = await OpenWindowAsync(profiles);
            await window.Player.OpenRomAsync("game.bin", Rom());
            window.Player.ShowProfiles();
            window.Player.PendingProfile = window.Player.ProfileItems.First(choice => choice.Id == "standin");
            await window.Player.ApplyProfileAsync();
            Assert.Equal("Stand-in", window.Player.Subtitle);
            window.Close();

            string hash = Convert.ToHexString(SHA1.HashData(Rom()));
            File.WriteAllText(Path.Combine(family, "own.json"), $"{{\"id\":\"own\",\"name\":\"Own board\",\"romSha1\":[\"{hash}\"],{buttons}}}");
            window = await OpenWindowAsync(profiles);
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal("Own board", window.Player.Subtitle);
            Assert.Equal("This game now has its own device profile: Own board.", window.Player.StatusText);
            window.Close();

            // Said once.
            window = await OpenWindowAsync(profiles);
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal("Own board", window.Player.Subtitle);
            Assert.StartsWith("Resumed", window.Player.StatusText, StringComparison.Ordinal);
            window.Close();
        });
    }

    [Fact]
    public Task ASecondWindowDoesNotTouchTheFirstOnesFiles()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow first = await OpenWindowAsync();
            var second = new MainWindow(new PlayerArguments(DataDirectory), () => null, () => null);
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
        uint value = *(uint*)(pixels.Address + (y * pixels.RowBytes) + (x * 4));
        return pixels.Format == Avalonia.Platform.PixelFormat.Bgra8888 ? value
            : (value & 0xFF00FF00) | ((value & 0xFF) << 16) | ((value >> 16) & 0xFF);
    }
}
