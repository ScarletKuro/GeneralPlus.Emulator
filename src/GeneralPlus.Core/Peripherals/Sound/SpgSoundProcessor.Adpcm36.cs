// SPDX-License-Identifier: BSD-3-Clause AND MIT
// Predictor table adapted from mobigoemu, Copyright (c) 2026 Samuele Voltan.
// See THIRD_PARTY_NOTICES.md for attribution, sources and coefficient limitations.
namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>SPG-family 16-channel sound processing unit (SPU) with PCM, IMA ADPCM and 36-sample ADPCM playback.</summary>
public sealed partial class SpgSoundProcessor
{
    private static readonly (int First, int Second)[] Adpcm36Filters =
    [
        (64, -33), (60, 0), (115, -52), (94, -46), (122, -60),
        (126, -63), (59, 5), (21, 17), (15, 17), (58, -2),
        (41, 7), (63, -14), (35, -1), (73, -21), (33, 6),
        (77, -16), (49, -7), (84, -24), (52, -16), (86, -35),
        (74, -33), (96, -45), (46, -4), (86, -26), (33, 20),
        (78, -36), (56, -15), (99, -39), (54, -23), (111, -52)
    ];

    private ushort decode_adpcm36_nybble(int channel, byte data)
    {
        ref Adpcm36State state = ref m_adpcm36_state[channel];
        int filter = (state.m_header >> 4) & 31;
        if (filter >= Adpcm36Filters.Length)
        {
            filter = 0;
        }
        (int first, int second) = Adpcm36Filters[filter];
        int residual = (data ^ 8) - 8;
        int prediction = ((state.Previous0 * first) + (state.Previous1 * second) + 32) >> 6;
        int decoded = ((residual << 12) >> (state.m_header & 15)) + prediction;
        short sample = (short)Math.Clamp(decoded, short.MinValue, short.MaxValue);
        state.Previous1 = state.Previous0;
        state.Previous0 = sample;
        return (ushort)(sample ^ 0x8000);
    }
}
