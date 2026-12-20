// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/audio_output.hpp.
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>Host-side post-processing of the SPU's interleaved stereo output.</summary>
public static class AudioOutput
{
    /// <summary>Replaces each left/right pair with their saturated sum so both speakers play the same mono signal.</summary>
    /// <param name="samples">Interleaved stereo samples, modified in place; a trailing unpaired sample is left untouched.</param>
    public static void CenterMono(Span<short> samples)
    {
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            short mono = (short)Math.Clamp(samples[i] + samples[i + 1], -32768, 32767);
            samples[i] = samples[i + 1] = mono;
        }
    }
}
