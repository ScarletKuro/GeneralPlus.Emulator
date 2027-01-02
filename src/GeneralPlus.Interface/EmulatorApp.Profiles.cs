// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Hosting;
using Microsoft.AspNetCore.Components.Forms;

namespace GeneralPlus.Interface;

public partial class EmulatorApp
{
    private string? _profileSettingKey;
    private ProfileList _profiles = new([]);
    private string? _pendingProfile = "auto";
    // The ROM whose device the open picker asks for. Nothing of it runs yet; without one the picker is for the open game.
    private (string Name, RomImage Rom)? _unknownRom;
    private bool _deviceChosen;
    private string? _profileError;
    private bool _profilePickerOpen;
    private bool _profileApplying;
    // An import or removal: the picker waits for it, as its list is filled again afterwards.
    private bool _profilesChanging;

    private void ProfileSelectionChanged(string selection)
    {
        _pendingProfile = selection;
        _profileError = null;
    }

    private async Task ShowProfilesAsync(bool fromHeader)
    {
        if (DialogOpen || Client.Controls is null || _interface is null)
        {
            return;
        }
        _pendingProfile = Client.ProfileSelection;
        await ShowPickerAsync(_interface, fromHeader);
    }

    /// <summary>
    /// Asks which device a ROM is from that no profile lists; null when the player goes back. A running game
    /// waits meanwhile and stays as it is.
    /// </summary>
    private async Task<string?> AskForDeviceAsync(string name, RomImage rom)
    {
        if (_interface is null || _profilePickerOpen)
        {
            return null;
        }
        if (CartridgeFile.DetectHeader(rom.Contents) is null && Client.ChoicesFor(rom, _catalog!).Count == 0)
        {
            throw new InvalidDataException(ProfileMessages.NotRecognised);
        }
        _unknownRom = (name, rom);
        _deviceChosen = false;
        _pendingProfile = null;
        try
        {
            await ShowPickerAsync(_interface, fromHeader: false);
            return _deviceChosen ? _pendingProfile : null;
        }
        finally
        {
            _unknownRom = null;
        }
    }

    private async Task ShowPickerAsync(InterfaceScript script, bool fromHeader)
    {
        _profilePickerOpen = true;
        _profileError = null;
        ListProfiles();
        StateHasChanged();
        bool playing = Client.Controls is not null;
        bool paused = Client.Paused;
        if (playing)
        {
            Client.ReleaseController();
            Client.SetPaused(true);
        }
        try
        {
            await script.ShowProfilePickerAsync(fromHeader, _pendingProfile);
        }
        finally
        {
            if (playing)
            {
                Client.SetPaused(paused);
            }
            _profilePickerOpen = false;
        }
    }

    private void ListProfiles()
    {
        _profiles = new ProfileList(_unknownRom is { } unknown ? Client.ChoicesFor(unknown.Rom, _catalog!) : Client.ProfileChoices);
    }

    private async Task ApplyProfileAsync()
    {
        if (_profileApplying || _profilesChanging || !_profilePickerOpen || _interface is null || _pendingProfile is not { } selection)
        {
            return;
        }
        if (_unknownRom is not null)
        {
            _deviceChosen = true;
            await _interface.CloseProfilePickerAsync();
            return;
        }
        _profileApplying = true;
        try
        {
            bool reopen = Client.UseOf(selection) == ProfileUse.AfterReopening;
            if (!reopen)
            {
                await Client.SelectProfileAsync(selection);
            }
            if (_profileSettingKey is not null)
            {
                await StoreSettingAsync(_profileSettingKey, RememberedProfile.Store(Client, selection));
            }
            if (Client.Controls is { } controls)
            {
                await _interface.SetGameKeysAsync(KeyboardMap.GameKeys(controls));
            }
            _message = reopen ? ProfileMessages.Reopen : null;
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

    private Task ImportProfileAsync(IBrowserFile file)
    {
        return ImportProfileAsync(new HostFile(file.Name, file.Size, file.OpenReadStream(long.MaxValue)));
    }

    private async Task PickProfileAsync()
    {
        try
        {
            if (await Host.PickFileAsync() is { } file)
            {
                await ImportProfileAsync(file);
            }
        }
        catch (EmulatorHostException exception)
        {
            ReportProfile($"The file could not be opened: {exception.Message}");
        }
    }

    // From the picker the profile is for the open game, and elsewhere for the ROM that did not open.
    private async Task ImportProfileAsync(HostFile file)
    {
        if (_profilesChanging)
        {
            return;
        }
        (string Name, RomImage Rom)? unopened = _profilePickerOpen ? null : _unopened;
        _profilesChanging = true;
        StateHasChanged();
        try
        {
            string json = await ReadProfileAsync(file);
            ChipFamily? game = (unopened ?? _unknownRom) is { } waiting ? CartridgeFile.DetectHeader(waiting.Rom.Contents)?.Family : Client.Controls?.Family;
            ProfileImport import = await Client.ImportProfileAsync(json, game);
            _catalog = import.Profiles;
            if (unopened is { } rom)
            {
                await OpenRomAsync(rom.Name, () => Task.FromResult(rom.Rom), import.Imported);
                return;
            }
            ListProfiles();
            bool usable = _profiles.Offered.Any(choice => choice.Controls.Id == import.Imported.Id && choice.Use != ProfileUse.OtherGames);
            _profileError = usable ? null : ProfileMessages.ForOtherGames(import.Imported);
            if (usable)
            {
                _pendingProfile = import.Imported.Id;
            }
            StateHasChanged();
            if (_interface is not null)
            {
                await _interface.ShowImportedProfilesAsync();
            }
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or EmulatorHostException)
        {
            ReportProfile(ProfileMessages.NotImported(file.Name, exception));
        }
        finally
        {
            _profilesChanging = false;
        }
    }

    private static async Task<string> ReadProfileAsync(HostFile file)
    {
        await using Stream contents = file.Contents;
        if (file.Size > ConfigurationJson.MaximumLength)
        {
            throw new InvalidDataException(ConfigurationJson.TooLong);
        }
        using var reader = new StreamReader(contents);
        return await reader.ReadToEndAsync();
    }

    private async Task RemoveProfileAsync(string id)
    {
        if (_profilesChanging)
        {
            return;
        }
        _profilesChanging = true;
        try
        {
            _catalog = await Client.RemoveProfileAsync(id);
            _profileError = null;
            ListProfiles();
            if (_pendingProfile == id)
            {
                _pendingProfile = _unknownRom is null ? Client.ProfileSelection : null;
            }
        }
        catch (EmulatorHostException exception)
        {
            ReportProfile($"The profile could not be removed: {exception.Message}");
        }
        finally
        {
            _profilesChanging = false;
        }
    }

    private async Task ExportProfileAsync()
    {
        try
        {
            await Client.ExportProfileAsync(_pendingProfile!);
            _profileError = null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or EmulatorHostException)
        {
            ReportProfile($"The profile could not be saved: {exception.Message}");
        }
    }

    // In the open dialog, or else in the status line.
    private void ReportProfile(string problem)
    {
        if (_profilePickerOpen)
        {
            _profileError = problem;
        }
        else
        {
            ReportFailure(problem);
        }
    }
}
