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
    // Applying, importing or removing one: the list stays open until it is filled again.
    private bool _changingProfiles;
    private bool _listingProfiles;
    private ProfileItem? _pendingProfile;
    private string? _profileError;
    private ProfileList _profiles = new([]);
    // The ROM whose device the open list asks for. Nothing of it runs yet; without one the list is for the open game.
    private (string Name, RomImage Rom)? _unknownRom;

    /// <summary>Whether the device list is open.</summary>
    public bool ProfilesOpen => _profilesOpen;

    /// <summary>Whether the list asks for the device of a ROM that no profile lists, before it is opened.</summary>
    public bool AskingForDevice => _unknownRom is not null;

    /// <summary>What the list is for.</summary>
    public string ProfilesTitle => AskingForDevice ? ProfileMessages.UnknownRom : "Device profile";

    /// <summary>What choosing a device does.</summary>
    public string ProfilesDescription => _unknownRom is { } unknown ? ProfileMessages.ChooseFor(unknown.Name)
        : "Choose the device your ROM was made for. This choice is remembered for this ROM.";

    /// <summary>What the button that takes the choice says.</summary>
    public string ApplyLabel => AskingForDevice ? "Open" : "Apply";

    /// <summary>Whether the list is long enough to search in.</summary>
    public bool ProfilesSearchable => _profiles.Searchable;

    /// <summary>What the search box says while it is empty.</summary>
    public string ProfileSearchHint => $"Search {_profiles.Offered.Count} devices";

    /// <summary>What the player looks for in the list.</summary>
    public string ProfileSearch
    {
        get => _profiles.Search;
        set
        {
            if (value != _profiles.Search)
            {
                _profiles.Search = value ?? "";
                FillProfiles();
                Refresh();
            }
        }
    }

    /// <summary>What the list says when it is empty, or null.</summary>
    public string? NoProfiles => _profiles.Found.Any() ? null : _profiles.Offered.Count == 0 ? ProfileMessages.NoneFits : ProfileMessages.NoneFound;

    /// <summary>The devices the game can run on, automatic choice first.</summary>
    public IReadOnlyList<ProfileItem> ProfileItems { get; private set; } = [];

    /// <summary>The highlighted device.</summary>
    public ProfileItem? PendingProfile
    {
        // Without a selection while the entries are replaced, so that the list takes it up again afterwards.
        get => _listingProfiles ? null : _pendingProfile;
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
    public string? ProfileHint => !AskingForDevice && _pendingProfile is { } choice && Client.RestartsDevice(choice.Id)
        ? ProfileMessages.Restart : null;

    /// <summary>Why the last attempt failed.</summary>
    public string? ProfileError => _profileError;

    /// <summary>Whether the highlighted device differs from the current one and can be applied.</summary>
    public bool CanApplyProfile => !_changingProfiles && _pendingProfile is { } choice && ProfileItems.Contains(choice)
        && (AskingForDevice || Client.CanApply(choice.Id));

    /// <summary>Whether the list can be changed or closed; not while an earlier change is under way.</summary>
    public bool CanChangeProfiles => !_changingProfiles;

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

    // A running game waits meanwhile and stays as it is when the player goes back.
    private void AskForDevice(string name, RomImage rom)
    {
        if (CartridgeFile.DetectHeader(rom.Contents) is null && Client.ChoicesFor(rom, _catalog!).Count == 0)
        {
            throw new InvalidDataException(ProfileMessages.NotRecognised);
        }
        CloseDialog();
        _unknownRom = (name, rom);
        ListProfiles(null);
        _profileError = null;
        _profilesOpen = true;
        _message = Playing ? null : ReadyMessage;
        if (Playing)
        {
            HoldGame();
        }
        Refresh();
    }

    /// <summary>Switch to the highlighted device and remember it for this ROM, or open the waiting ROM with it.</summary>
    public async Task ApplyProfileAsync()
    {
        if (!CanApplyProfile || _pendingProfile is not { } choice)
        {
            return;
        }
        if (_unknownRom is { } unknown)
        {
            CloseDialog();
            await OpenRomAsync(unknown.Name, unknown.Rom, chosen: choice.Id);
            return;
        }
        _changingProfiles = true;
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
        _changingProfiles = false;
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
        // The player may have gone back while the file was read.
        if (_changingProfiles || (!_profilesOpen && unopened is null))
        {
            return;
        }
        try
        {
            using var reader = new StreamReader(new MemoryStream(file));
            ChipFamily? game = (unopened ?? _unknownRom) is { } waiting ? CartridgeFile.DetectHeader(waiting.Rom.Contents)?.Family : Client.Controls?.Family;
            ProfileImport import = await WhileOpenAsync(Client.ImportProfileAsync(await reader.ReadToEndAsync(), game));
            _catalog = import.Profiles;
            if (unopened is { } rom)
            {
                await OpenRomAsync(rom.Name, rom.Rom, chosen: import.Imported.Id);
                return;
            }
            ListProfiles(_pendingProfile?.Id);
            bool usable = _profiles.Offered.Any(choice => choice.Controls.Id == import.Imported.Id && choice.Use != ProfileUse.OtherGames);
            if (usable)
            {
                _pendingProfile = ProfileItems.First(item => item.Id == import.Imported.Id);
            }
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
        if (_changingProfiles)
        {
            return;
        }
        try
        {
            _catalog = await WhileOpenAsync(Client.RemoveProfileAsync(id));
            ListProfiles(_pendingProfile?.Id);
            _profileError = null;
            Refresh();
        }
        catch (EmulatorHostException exception)
        {
            ReportProfile($"The profile could not be removed: {exception.Message}");
        }
    }

    // Keeps the list from being closed or changed again until this change is made.
    private async Task<T> WhileOpenAsync<T>(Task<T> change)
    {
        _changingProfiles = true;
        Refresh();
        try
        {
            return await change;
        }
        finally
        {
            _changingProfiles = false;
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
        _profiles = new ProfileList(_unknownRom is { } unknown ? Client.ChoicesFor(unknown.Rom, _catalog!) : Client.ProfileChoices);
        FillProfiles();
        _pendingProfile = ProfileItems.FirstOrDefault(item => item.Id == highlighted)
            ?? (AskingForDevice ? null : ProfileItems.First(item => item.Id == Client.ProfileSelection));
    }

    private void FillProfiles()
    {
        IEnumerable<ProfileItem> found = _profiles.Found.Select(ProfileItem.Of);
        ProfileItems = !AskingForDevice && Client.AutomaticControls is { } detected
            ? [new ProfileItem("auto", "Automatic", ProfileMessages.Automatic(detected)), .. found] : [.. found];
        _listingProfiles = true;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ProfileItems)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PendingProfile)));
        _listingProfiles = false;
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
