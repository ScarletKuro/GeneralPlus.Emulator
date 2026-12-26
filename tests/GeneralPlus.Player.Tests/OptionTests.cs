// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>The keyboard dialog, the BIOS and a folder of profiles, in the real window.</summary>
public sealed class OptionTests : WindowTest
{
    /// <summary>Settings saved before there was a volume hold none.</summary>
    [Fact]
    public void SettingsWithoutAVolumeStartAtHalf()
    {
        PlayerSettings? settings = JsonSerializer.Deserialize("""{ "showControls": true, "keys": {} }""", PlayerJsonContext.Default.PlayerSettings);

        Assert.NotNull(settings);
        Assert.Equal(50, settings.Volume);
    }

    [Fact]
    public Task TheVolumeIsSetWithTheSliderAndRemembered()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            window.Sound.Flyout?.ShowAt(window.Sound);
            await Task.Delay(50);
            Slider level = window.GetVisualDescendants().OfType<Slider>().Single();
            Assert.Equal(50, level.Value);
            window.Player.Client.SetMuted(true);

            level.Value = 30;
            Assert.Equal(30, window.Player.Client.Volume);
            Assert.False(window.Player.Client.Muted);
            await CaptureAsync(window, "volume");
            window.Sound.Flyout?.Hide();
            window.Close();

            window = await OpenWindowAsync();
            Assert.Equal(30, window.Player.Client.Volume);
            window.Close();
        });
    }

    [Fact]
    public Task AChosenKeyPlaysAndIsRemembered()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            window.Player.ShowKeys();
            Assert.True(window.Player.Paused);
            window.Player.ChooseKeyFor("Space");
            window.KeyPressQwerty(PhysicalKey.F11, RawInputModifiers.None);
            Assert.True(window.Player.ChoosingKey);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.ChoosingKey);
            Assert.True(window.Player.KeysOpen);
            window.Player.ChooseKeyFor("Space");
            window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.P, RawInputModifiers.None);
            Click(window, "Button A");
            Assert.True(window.Player.ChoosingKey);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.False(window.Player.ChoosingKey);
            Assert.Equal("Enter", window.Player.Keys.NameFor("KeyZ"));
            Click(window, "Button A");
            window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.DialogOpen);
            Assert.False(window.Player.Paused);
            Assert.Contains("P Pause", window.Player.KeyboardHints, StringComparison.Ordinal);

            GameButton button = window.GetVisualDescendants().OfType<GameButton>().First(item => item.KeyCode == "KeyZ");
            window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
            Assert.Contains("down", button.Classes);
            window.KeyReleaseQwerty(PhysicalKey.A, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Z, RawInputModifiers.None);
            Assert.DoesNotContain("down", button.Classes);
            window.Close();

            window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", Rom());
            window.KeyPressQwerty(PhysicalKey.P, RawInputModifiers.None);
            Assert.True(window.Player.Paused);
            window.Player.RestoreKeys();
            Assert.False(window.Player.KeysChanged);
            window.Close();
        });
    }

    [Fact]
    public Task HelpShowsTheChosenKeysAndHoldsTheGame()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Assert.False(window.Player.HelpOpen);
            await window.Player.OpenRomAsync("game.bin", Rom());
            window.Player.ShowKeys();
            window.Player.ChooseKeyFor("KeyZ");
            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Assert.True(window.Player.ChoosingKey);
            window.KeyPressQwerty(PhysicalKey.A, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Assert.False(window.Player.HelpOpen);
            window.Player.CloseDialog();

            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Assert.True(window.Player.HelpOpen);
            Assert.True(window.Player.Paused);
            Assert.Equal(window.Player.Client.Controls?.ButtonCount, window.Player.HelpControls.Count);
            Assert.Equal(["A"], window.Player.HelpControls[0].Keys);
            window.KeyPressQwerty(PhysicalKey.F1, RawInputModifiers.None);
            Assert.False(window.Player.HelpOpen);
            Assert.False(window.Player.Paused);
            Click(window, "How to play");
            Assert.True(window.Player.HelpOpen);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.HelpOpen);
            window.Close();
        });
    }

    private static void Click(MainWindow window, string function)
    {
        Dispatcher.UIThread.RunJobs();
        Button line = window.GetVisualDescendants().OfType<Button>().First(item => AutomationProperties.GetName(item) == function);
        Point place = Center(line, window);
        window.MouseDown(place, MouseButton.Left);
        window.MouseUp(place, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    [Fact]
    public Task ABiosStartsGamesWithSavesOfTheirOwn()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            string bios = Path.Combine(DataDirectory, "bios.bin");
            await File.WriteAllBytesAsync(bios, new byte[100]);
            await window.Player.ChooseBootRomAsync(bios);
            Assert.False(window.Player.HasBootRom);
            Assert.Contains("is not a BIOS image", window.Player.StatusText, StringComparison.Ordinal);

            await window.Player.OpenRomAsync("game.bin", Rom());
            await File.WriteAllBytesAsync(bios, new byte[PlayerViewModel.BootRomSize]);
            await window.Player.ChooseBootRomAsync(bios);
            Assert.Equal("Started from the BIOS.", window.Player.StatusText);
            Assert.Equal("bios.bin", window.Player.BootRomName);
            window.Close();
            Assert.Equal(2, Directory.GetFiles(Path.Combine(DataDirectory, "saves"), "*.sav").Length);

            window = await OpenWindowAsync();
            Assert.True(window.Player.HasBootRom);
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.StartsWith("Resumed", window.Player.StatusText, StringComparison.Ordinal);
            await window.Player.RemoveBootRomAsync();
            Assert.False(window.Player.HasBootRom);
            Assert.StartsWith("Resumed", window.Player.StatusText, StringComparison.Ordinal);
            await window.Player.ChooseBootRomAsync(bios);
            window.Close();

            // A file that is gone is reported, and games start without it.
            File.Delete(bios);
            window = await OpenWindowAsync();
            Assert.False(window.Player.HasBootRom);
            Assert.StartsWith("The BIOS could not be read", window.Player.StatusText, StringComparison.Ordinal);
            window.Close();
        });
    }

    [Fact]
    public Task ProfilesCanComeFromAFolder()
    {
        return OnInterfaceThread(async () =>
        {
            string profiles = Path.Combine(DataDirectory, "profiles");
            Directory.CreateDirectory(Path.Combine(profiles, "gpl951xx"));
            await File.WriteAllTextAsync(Path.Combine(profiles, "gpl951xx", "mine.json"), """
                {"id":"mine","name":"My board","isDefault":true,"buttons":{"A":[{"port":"B","bit":0,"activeLow":true}]}}
                """);
            var window = new MainWindow(new PlayerArguments(DataDirectory, ProfileDirectory: profiles), () => Audio, () => null);
            window.Show();
            await Until(() => window.Player.Ready);
            await window.Player.OpenRomAsync("game.bin", Rom());
            Assert.Equal("My board", window.Player.Client.AutomaticControls?.Name);
            Assert.Single(window.Player.Client.CompatibleProfiles);
            window.Close();
        });
    }
}
