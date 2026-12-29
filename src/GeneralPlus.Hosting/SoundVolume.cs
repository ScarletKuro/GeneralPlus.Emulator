// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>Scales a host's sound to the chosen volume.</summary>
internal sealed class SoundVolume
{
    // The gain the last frame ended at; none after silence, which leaves nothing to fade from.
    private float? _applied;

    /// <summary>The amplitude to play at, from 0 for silence to 1 for the device's own level.</summary>
    public float Gain { get; set; } = 1;

    /// <summary>Playing stopped: the next frame starts at the gain chosen by then.</summary>
    public void Rest()
    {
        _applied = null;
    }

    /// <summary>Scales a frame of sound, moving to a new gain across it so that the change does not click.</summary>
    public void Apply(Span<short> samples)
    {
        float from = _applied ?? Gain;
        _applied = Gain;
        if (from == 1 && Gain == 1)
        {
            return;
        }
        float step = (Gain - from) / samples.Length;
        for (int index = 0; index < samples.Length; index++)
        {
            samples[index] = (short)(samples[index] * (from + (step * (index + 1))));
        }
    }
}
