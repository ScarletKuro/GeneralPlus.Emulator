// SPDX-License-Identifier: GPL-2.0-or-later
using System.ComponentModel;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Choosing the device a ROM was made for.
internal sealed partial class PlayerViewModel
{
    private bool _profilesOpen;
    private bool _applyingProfile;
    private bool _listingProfiles;
    private ProfileItem? _pendingProfile;
    private string? _profileError;

    /// <summary>Whether the device list is open.</summary>
    public bool ProfilesOpen => _profilesOpen;

    /// <summary>The devices the open game can run on, automatic choice first.</summary>
    public IReadOnlyList<ProfileItem> ProfileItems { get; private set; } = [];

    /// <summary>The highlighted device.</summary>
    public ProfileItem? PendingProfile
    {
        get => _pendingProfile;
        set
        {
            // The list clears its selection, or keeps an earlier one, while its entries are replaced.
            if (!_listingProfiles && value is not null && value != _pendingProfile)
            {
                _pendingProfile = value;
                _profileError = null;
                Refresh();
            }
        }
    }

    /// <summary>A warning when applying the highlighted device restarts it.</summary>
    public string? ProfileHint => _pendingProfile is { } choice && Client.RestartsDevice(choice.Id)
        ? ProfileMessages.Restart : null;

    /// <summary>Why the last attempt failed.</summary>
    public string? ProfileError => _profileError;

    /// <summary>Whether the highlighted device differs from the current one and can be applied.</summary>
    public bool CanApplyProfile => !_applyingProfile && _pendingProfile is { } choice && Client.CanApply(choice.Id);

    /// <summary>Open the device list.</summary>
    public void ShowProfiles()
    {
        if (!Playing || DialogOpen)
        {
            return;
        }
        ListProfiles(Client.ProfileSelection);
        _profileError = null;
        _profilesOpen = true;
        HoldGame();
    }

    /// <summary>Switch to the highlighted device and remember it for this ROM.</summary>
    public async Task ApplyProfileAsync()
    {
        if (!CanApplyProfile || _pendingProfile is not { } choice)
        {
            return;
        }
        _applyingProfile = true;
        Refresh();
        try
        {
            bool reopen = Client.UseOf(choice.Id) == ProfileUse.AfterReopening;
            if (!reopen)
            {
                await Client.SelectProfileAsync(choice.Id);
            }
            _message = reopen ? ProfileMessages.Reopen : null;
        }
        catch (EmulatorHostException exception)
        {
            _profileError = $"The profile could not be changed: {exception.Message}";
        }
        _applyingProfile = false;
        if (_profileError is not null)
        {
            Refresh();
            return;
        }
        if (_romHash is not null)
        {
            RememberProfile(_romHash, RememberedProfile.Store(Client, choice.Id));
        }
        CloseDialog();
    }

    /// <summary>Whether a ROM did not open that an imported profile may open.</summary>
    public bool CanImportForRom => _unopened is not null && !DialogOpen;

    /// <summary>
    /// Adds the device profile in a file: for the open game from the device list, or else for the ROM
    /// that did not open, which is then tried again.
    /// </summary>
    public async Task ImportProfileAsync(string fileName, byte[] file)
    {
        (string Name, RomImage Rom)? unopened = _profilesOpen ? null : _unopened;
        try
        {
            using var reader = new StreamReader(new MemoryStream(file));
            ChipFamily? game = unopened is { } waiting ? CartridgeFile.DetectHeader(waiting.Rom.Contents)?.Family : Client.Controls?.Family;
            ProfileImport import = await Client.ImportProfileAsync(await reader.ReadToEndAsync(), game);
            _catalog = import.Profiles;
            if (unopened is { } rom)
            {
                await OpenRomAsync(rom.Name, rom.Rom, imported: import.Imported);
                return;
            }
            bool usable = Client.UseOf(import.Imported.Id) != ProfileUse.OtherGames;
            ListProfiles(usable ? import.Imported.Id : _pendingProfile?.Id);
            _profileError = usable ? null : ProfileMessages.ForOtherGames(import.Imported);
            Refresh();
        }
        catch (EmulatorHostException exception)
        {
            ReportProfile(ProfileMessages.NotImported(fileName, exception));
        }
    }

    /// <summary>Forgets an imported device profile.</summary>
    public async Task RemoveProfileAsync(string id)
    {
        try
        {
            _catalog = await Client.RemoveProfileAsync(id);
            ListProfiles(_pendingProfile?.Id);
            _profileError = null;
            Refresh();
        }
        catch (EmulatorHostException exception)
        {
            ReportProfile($"The profile could not be removed: {exception.Message}");
        }
    }

    /// <summary>Asks where to save the highlighted device's profile, to change or share it.</summary>
    public async Task ExportProfileAsync()
    {
        try
        {
            await Client.ExportProfileAsync(_pendingProfile?.Id ?? "auto");
        }
        catch (Exception exception) when (exception is EmulatorHostException or IOException or UnauthorizedAccessException)
        {
            ReportProfile($"The profile could not be saved: {exception.Message}");
        }
    }

    // Highlights the current device where the wanted one is not in the list.
    private void ListProfiles(string? highlighted)
    {
        ProfileItems = [new ProfileItem("auto", "Automatic", ProfileMessages.Automatic(Client)), .. Client.ProfileChoices.Select(ProfileItem.Of)];
        _listingProfiles = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ProfileItems)));
        _listingProfiles = false;
        _pendingProfile = ProfileItems.FirstOrDefault(item => item.Id == highlighted)
            ?? ProfileItems.First(item => item.Id == Client.ProfileSelection);
    }

    // In the open device list, or else in the status line.
    private void ReportProfile(string problem)
    {
        if (_profilesOpen)
        {
            _profileError = problem;
            Refresh();
        }
        else
        {
            Report(problem);
        }
    }

    private void RememberProfile(string romHash, string stored)
    {
        Remember(_settings with
        {
            Profiles = new Dictionary<string, string>(_settings.Profiles) { [romHash] = stored },
        });
    }
}
