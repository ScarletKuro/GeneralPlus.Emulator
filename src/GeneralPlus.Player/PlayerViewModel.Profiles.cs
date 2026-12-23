// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Hosting;

namespace GeneralPlus.Player;

// Choosing the device a ROM was made for.
internal sealed partial class PlayerViewModel
{
    private bool _profilesOpen;
    private bool _applyingProfile;
    private ProfileChoice? _pendingProfile;
    private string? _profileError;

    /// <summary>Whether the device list is open.</summary>
    public bool ProfilesOpen => _profilesOpen;

    /// <summary>The devices the open game can run on, automatic choice first.</summary>
    public IReadOnlyList<ProfileChoice> ProfileChoices { get; private set; } = [];

    /// <summary>The highlighted device.</summary>
    public ProfileChoice? PendingProfile
    {
        get => _pendingProfile;
        set
        {
            // The list clears its selection while its entries are replaced.
            if (value is not null && value != _pendingProfile)
            {
                _pendingProfile = value;
                _profileError = null;
                Refresh();
            }
        }
    }

    /// <summary>A warning when applying the highlighted device restarts it.</summary>
    public string? ProfileHint => _pendingProfile is { } choice && Client.RestartsDevice(choice.Id)
        ? "Applying this profile restarts the device. In-game saved progress is kept; unsaved changes may be lost. "
            + "Date/time setup may appear again."
        : null;

    /// <summary>Why the last attempt failed.</summary>
    public string? ProfileError => _profileError;

    /// <summary>Whether the highlighted device differs from the current one and can be applied.</summary>
    public bool CanApplyProfile => !_applyingProfile && _pendingProfile is { } choice && choice.Id != Client.ProfileSelection;

    /// <summary>Open the device list.</summary>
    public void ShowProfiles()
    {
        if (!Playing || DialogOpen)
        {
            return;
        }
        string automatic = Client.AutomaticControls?.Name ?? "";
        ProfileChoices =
        [
            new ProfileChoice("auto", "Automatic", Client.AutomaticProfileMatched
                ? $"Detected: {automatic}" : $"No fingerprint match. Uses {automatic}."),
            .. Client.CompatibleProfiles.OrderBy(profile => profile.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(profile => new ProfileChoice(profile.Id, profile.Name)),
        ];
        _pendingProfile = ProfileChoices.First(choice => choice.Id == Client.ProfileSelection);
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
            await Client.SelectProfileAsync(choice.Id);
            _message = null;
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
            RememberProfile(_romHash, RememberedProfile.Store(Client));
        }
        CloseDialog();
    }

    private void RememberProfile(string romHash, string stored)
    {
        Remember(_settings with
        {
            Profiles = new Dictionary<string, string>(_settings.Profiles) { [romHash] = stored },
        });
    }
}
