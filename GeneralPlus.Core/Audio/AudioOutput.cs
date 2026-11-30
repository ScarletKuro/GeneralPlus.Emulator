// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/audio_output.hpp.
namespace GeneralPlus.Core.Audio;

public static class AudioOutput
{
    public static void CenterMono(Span<short> samples)
    {
        for (int i = 0; i + 1 < samples.Length; i += 2)
        {
            short mono = (short)Math.Clamp(samples[i] + samples[i + 1], -32768, 32767);
            samples[i] = samples[i + 1] = mono;
        }
    }
}
