// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

// The volume.
internal sealed partial class PlayerViewModel
{
    /// <summary>The volume in percent. Changing it also ends a mute.</summary>
    public int Volume
    {
        get => Client.Volume;
        set
        {
            if (value != Client.Volume)
            {
                Client.SetVolume(value);
            }
        }
    }

    /// <summary>Whether nothing is heard.</summary>
    public bool Silent => Client.Silent;

    /// <summary>Whether sound plays in the lower half of the volume.</summary>
    public bool SoundLow => !Silent && Volume < 50;

    /// <summary>Whether sound plays in the upper half of the volume.</summary>
    public bool SoundHigh => !Silent && Volume >= 50;

    /// <summary>Turn sound off or on.</summary>
    public void ToggleSound() => Client.ToggleSound();

    /// <summary>Keep the volume for the next start.</summary>
    public void RememberVolume()
    {
        if (_settings.Volume != Volume)
        {
            Remember(_settings with { Volume = Volume });
        }
    }
}
