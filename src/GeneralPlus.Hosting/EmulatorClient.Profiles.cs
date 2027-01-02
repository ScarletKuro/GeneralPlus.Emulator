// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Hosting;

// Choosing, importing and removing device profiles.
public sealed partial class EmulatorClient
{
    // The open game as profiles see it.
    private RomIdentity? _rom;

    /// <summary>
    /// The profiles to offer for the open game: every imported one, so that it can be removed, then the
    /// installed ones the game can switch to. For a ROM no profile lists, those that need it to be opened
    /// again are among them, as the player may have chosen a wrong device.
    /// </summary>
    public IReadOnlyList<ProfileChoice> ProfileChoices { get; private set; } = [];

    /// <summary>
    /// The profiles to offer for a ROM that none lists, before it is opened: those it could start with.
    /// Empty for a file that is not recognised.
    /// </summary>
    public IReadOnlyList<ProfileChoice> ChoicesFor(RomImage rom, DeviceProfileCatalog catalog)
    {
        return
        [
            .. catalog.Candidates(RomIdentity.Of(rom), _host.HasBootRom)
                .Select(profile => new ProfileChoice(profile, ProfileUse.Now, profile.Id == Controls?.Id))
        ];
    }

    /// <summary>When the open game can run with a profile, or with the automatic one.</summary>
    public ProfileUse UseOf(string selection)
    {
        return Controls is { } running && Find(selection) is { } controls ? UseOf(running, controls) : ProfileUse.OtherGames;
    }

    /// <summary>Whether choosing a profile changes anything; an imported one may have been updated since the game opened.</summary>
    public bool CanApply(string selection)
    {
        return Find(selection) is { } controls && UseOf(selection) != ProfileUse.OtherGames
            && (selection != ProfileSelection || controls != Controls);
    }

    /// <summary>Whether choosing a profile would restart the device.</summary>
    public bool RestartsDevice(string selection)
    {
        return Find(selection) is { } controls && controls != Controls && UseOf(selection) == ProfileUse.Now;
    }

    /// <summary>
    /// Adds the profile in <paramref name="json"/> to those of the host. The running game keeps its board
    /// until the player chooses another.
    /// </summary>
    /// <param name="json">The profile's file.</param>
    /// <param name="game">The chip family of the game it is for, if known.</param>
    public async Task<ProfileImport> ImportProfileAsync(string json, ChipFamily? game)
    {
        ProfileImport import = await _host.ImportProfileAsync(json, game);
        UseProfiles(import.Profiles);
        return import;
    }

    /// <summary>Forgets an imported profile the running game does not use; gives those that are left.</summary>
    public async Task<DeviceProfileCatalog> RemoveProfileAsync(string id)
    {
        if (Controls?.Id == id)
        {
            throw new EmulatorHostException("The running game uses this profile. Choose another one first.");
        }
        DeviceProfileCatalog profiles = await _host.RemoveProfileAsync(id);
        UseProfiles(profiles);
        return profiles;
    }

    /// <summary>Hands a profile's file to the player: to change and import it, or to pass it on.</summary>
    public Task ExportProfileAsync(string selection)
    {
        HandheldControls controls = Find(selection) ?? throw new EmulatorHostException("That device profile is unavailable.");
        return _host.ExportProfileAsync(controls.Definition.Id + ".json", _catalog!.TextOf(controls.Id));
    }

    private HandheldControls? Find(string selection)
    {
        return selection == "auto" ? AutomaticControls : _catalog?.Profiles.FirstOrDefault(profile => profile.Id == selection);
    }

    private static ProfileUse UseOf(HandheldControls running, HandheldControls controls)
    {
        if (running.Family != controls.Family || running.Cartridge != controls.Cartridge)
        {
            return ProfileUse.OtherGames;
        }
        return running.CanSwitchTo(controls) ? ProfileUse.Now : ProfileUse.AfterReopening;
    }

    // Changed profiles for the open game, if there is one.
    private void UseProfiles(DeviceProfileCatalog profiles)
    {
        if (_rom is null || Controls is not { } running)
        {
            return;
        }
        _catalog = profiles;
        AutomaticControls = profiles.Match(_rom);
        if (ProfileSelection == "auto" && AutomaticControls?.Id != running.Id)
        {
            // What is automatic now is not what runs.
            ProfileSelection = running.Id;
        }
        ListProfiles(running);
        Changed?.Invoke();
    }

    private void ListProfiles(HandheldControls running)
    {
        ProfileChoices =
        [
            .. _catalog!.Profiles
                .Select(profile => new ProfileChoice(profile, UseOf(running, profile), profile.Id == running.Id))
                .Where(choice => choice.Controls.Imported || choice.Use == ProfileUse.Now
                    || (AutomaticControls is null && choice.Use == ProfileUse.AfterReopening))
        ];
    }
}
