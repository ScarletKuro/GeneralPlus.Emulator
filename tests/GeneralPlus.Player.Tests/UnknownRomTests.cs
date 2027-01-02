// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using GeneralPlus.Hosting;
using Xunit;

namespace GeneralPlus.Player.Tests;

/// <summary>Opening a ROM that no device profile lists: the player says which device it is from, and nothing runs before.</summary>
public sealed class UnknownRomTests : WindowTest
{
    private static readonly Func<Task<byte[]?>> _read = () => Task.FromResult<byte[]?>(Rom());

    [Fact]
    public Task TheGameStartsOnceItsDeviceIsChosen()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", _read);
            Assert.True(window.Player.AskingForDevice);
            Assert.Equal(ProfileMessages.UnknownRom, window.Player.ProfilesTitle);
            Assert.False(window.Player.Playing);
            Assert.Null(window.Player.PendingProfile);
            Assert.False(window.Player.CanApplyProfile);
            Assert.DoesNotContain(window.Player.ProfileItems, item => item.Id is "auto" or "behero");
            await CaptureAsync(window, "unknown-rom");

            window.ProfileSearch.Text = "punirunes";
            Assert.NotEmpty(window.Player.ProfileItems);
            Assert.All(window.Player.ProfileItems, item => Assert.Contains("punirunes", item.Name + item.Id, StringComparison.OrdinalIgnoreCase));
            await CaptureAsync(window, "unknown-rom-search");
            ProfileItem device = window.Player.ProfileItems[0];
            window.Profiles.SelectedItem = device;
            Assert.True(window.Player.CanApplyProfile);
            window.ProfileSearch.Text = "puni";
            Assert.Equal(device, window.Profiles.SelectedItem);
            window.ProfileSearch.Text = "nothing";
            Assert.Equal(ProfileMessages.NoneFound, window.Player.NoProfiles);
            Assert.False(window.Player.CanApplyProfile);
            window.ProfileSearch.Text = "";
            Assert.Equal(device, window.Profiles.SelectedItem);
            Assert.False(window.Player.Playing);

            await window.Player.ApplyProfileAsync();
            Assert.False(window.Player.DialogOpen);
            Assert.Equal(device.Name, window.Player.Subtitle);
            window.Close();

            window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", _read);
            Assert.False(window.Player.AskingForDevice);
            Assert.Equal(device.Name, window.Player.Subtitle);
            window.Close();
        });
    }

    [Fact]
    public Task GoingBackKeepsTheRunningGame()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("unknown.bin", _read);
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
            Assert.False(window.Player.DialogOpen);
            Assert.StartsWith("Ready when you are", window.Player.StatusText, StringComparison.Ordinal);

            byte[] first = Rom();
            first[^1] = 0;
            await window.Player.OpenRomAsync("first.bin", first);
            string device = window.Player.Subtitle;
            await window.Player.OpenRomAsync("unknown.bin", _read);
            Assert.True(window.Player.Paused);
            window.Player.PendingProfile = window.Player.ProfileItems[^1];
            window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);

            Assert.False(window.Player.DialogOpen);
            Assert.False(window.Player.Paused);
            Assert.Equal(device, window.Player.Subtitle);
            await window.Player.OpenRomAsync("unknown.bin", _read);
            Assert.True(window.Player.AskingForDevice);
            window.Close();
        });
    }

    [Fact]
    public Task AnImportedProfileIsHighlightedForTheWaitingRom()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", _read);
            await window.Player.ImportProfileAsync("mine.json", "{\"id\":\"mine\",\"name\":\"Mine\",\"buttons\":{\"A\":[{\"port\":\"B\",\"bit\":0,\"activeLow\":true}]}}"u8.ToArray());
            Assert.Equal("Mine", window.Player.PendingProfile?.Name);
            Assert.False(window.Player.Playing);

            await window.Player.ApplyProfileAsync();
            Assert.Equal("Mine", window.Player.Subtitle);
            window.Close();
        });
    }

    [Fact]
    public Task TheQuestionWaitsForAnImport()
    {
        return OnInterfaceThread(async () =>
        {
            byte[] profile = "{\"id\":\"mine\",\"name\":\"Mine\",\"buttons\":{\"A\":[{\"port\":\"B\",\"bit\":0,\"activeLow\":true}]}}"u8.ToArray();
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("game.bin", _read);
            Task import = window.Player.ImportProfileAsync("mine.json", profile);
            Assert.False(window.Player.CanChangeProfiles);
            window.Player.CloseDialog();
            await import;
            Assert.True(window.Player.AskingForDevice);
            Assert.Equal("Mine", window.Player.PendingProfile?.Name);

            // Its file was still being read when the player went back.
            window.Player.CloseDialog();
            Assert.False(window.Player.DialogOpen);
            await window.Player.ImportProfileAsync("mine.json", profile);
            Assert.False(window.Player.DialogOpen);
            window.Close();
        });
    }

    [Fact]
    public Task AFileThatIsNoGameIsRefusedWithoutAQuestion()
    {
        return OnInterfaceThread(async () =>
        {
            MainWindow window = await OpenWindowAsync();
            await window.Player.OpenRomAsync("empty.bin", new byte[0x100000]);
            Assert.False(window.Player.DialogOpen);
            Assert.Contains(ProfileMessages.NotRecognised, window.Player.StatusText, StringComparison.Ordinal);
            window.Close();
        });
    }
}
