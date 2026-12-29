// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/audio_output.hpp.
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Host-side post-processing of the SPU's interleaved stereo output.</summary>
public static class AudioOutput
{
    /// <summary>
    /// Mixes both channels into one, their saturated sum, for the host to play on every speaker.
    /// The devices have a single speaker, and boards often drive only one of the chip's two
    /// channels, which stereo playback would put in one ear.
    /// </summary>
    /// <param name="stereo">Interleaved left and right samples.</param>
    /// <param name="mono">Receives one sample for each pair.</param>
    public static void MixMono(ReadOnlySpan<short> stereo, Span<short> mono)
    {
        for (int frame = 0; frame < mono.Length; frame++)
        {
            mono[frame] = (short)Math.Clamp(stereo[2 * frame] + stereo[(2 * frame) + 1], short.MinValue, short.MaxValue);
        }
    }
}
