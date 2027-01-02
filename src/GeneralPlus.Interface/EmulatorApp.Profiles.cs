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
    private string _pendingProfile = "auto";
    private string? _profileError;
    private bool _profilePickerOpen;
    private bool _profileApplying;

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
        _profilePickerOpen = true;
        Client.ReleaseController();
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
            bool reopen = Client.UseOf(_pendingProfile) == ProfileUse.AfterReopening;
            if (!reopen)
            {
                await Client.SelectProfileAsync(_pendingProfile);
            }
            if (_profileSettingKey is not null)
            {
                await StoreSettingAsync(_profileSettingKey, RememberedProfile.Store(Client, _pendingProfile));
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
        (string Name, RomImage Rom)? unopened = _profilePickerOpen ? null : _unopened;
        try
        {
            string json = await ReadProfileAsync(file);
            ChipFamily? game = unopened is { } waiting ? CartridgeFile.DetectHeader(waiting.Rom.Contents)?.Family : Client.Controls?.Family;
            ProfileImport import = await Client.ImportProfileAsync(json, game);
            _catalog = import.Profiles;
            if (unopened is { } rom)
            {
                await OpenRomAsync(rom.Name, () => Task.FromResult(rom.Rom), import.Imported);
                return;
            }
            _profileError = null;
            if (Client.UseOf(import.Imported.Id) == ProfileUse.OtherGames)
            {
                _profileError = ProfileMessages.ForOtherGames(import.Imported);
            }
            else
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
        try
        {
            _catalog = await Client.RemoveProfileAsync(id);
            _profileError = null;
            if (_pendingProfile == id)
            {
                _pendingProfile = Client.ProfileSelection;
            }
        }
        catch (EmulatorHostException exception)
        {
            ReportProfile($"The profile could not be removed: {exception.Message}");
        }
    }

    private async Task ExportProfileAsync()
    {
        try
        {
            await Client.ExportProfileAsync(_pendingProfile);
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
