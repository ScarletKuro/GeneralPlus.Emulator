// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;
using System.Security.Cryptography;

namespace GeneralPlus.Interface;

public partial class EmulatorApp
{
    private string? _profileSettingKey;
    private string _pendingProfile = "auto";
    private string? _profileError;
    private bool _profilePickerOpen;
    private bool _profileApplying;

    private string ProfileName => Client.ProfileSelection == "auto" && !Client.AutomaticProfileMatched
        ? "No matching profile" : Client.Controls?.Name ?? "Device profile";

    private string ProfileSummary => Client.ProfileSelection == "auto" ? $"Automatic · {ProfileName}" : ProfileName;

    private bool ProfileRestartsDevice => (_pendingProfile == "auto" ? Client.AutomaticControls
        : _catalog?.Profiles.FirstOrDefault(profile => profile.Id == _pendingProfile))?.Id != Client.Controls?.Id;

    private static string ProfileSettingKey(byte[] rom)
    {
        return "profile:" + Convert.ToHexString(SHA256.HashData(rom));
    }

    private void ProfileSelectionChanged(string selection)
    {
        _pendingProfile = selection;
        _profileError = null;
    }

    private async Task ShowProfilesAsync(bool fromHeader)
    {
        if (_profilePickerOpen || _restarting || Client.Controls is null || _interface is null)
        {
            return;
        }
        _profilePickerOpen = true;
        _pendingProfile = Client.ProfileSelection;
        _profileError = null;
        bool paused = Client.Paused;
        Client.SetPaused(true);
        try
        {
            await _interface.ShowProfilePickerAsync(fromHeader, _pendingProfile);
        }
        finally
        {
            Client.SetPaused(paused);
            _profilePickerOpen = false;
        }
    }

    private async Task ApplyProfileAsync()
    {
        if (_profileApplying || !_profilePickerOpen || _interface is null)
        {
            return;
        }
        _profileApplying = true;
        try
        {
            await Client.SelectProfileAsync(_pendingProfile);
            if (_profileSettingKey is not null)
            {
                await StoreSettingAsync(_profileSettingKey, Client.ProfileSelection);
            }
            if (Client.Controls is { } controls)
            {
                await _interface.SetGameKeysAsync(KeyboardMap.GameKeys(controls));
            }
            _message = null;
            await _interface.CloseProfilePickerAsync();
        }
        catch (EmulatorHostException exception)
        {
            _profileError = $"The profile could not be changed: {exception.Message}";
        }
        finally
        {
            _profileApplying = false;
        }
    }
}
