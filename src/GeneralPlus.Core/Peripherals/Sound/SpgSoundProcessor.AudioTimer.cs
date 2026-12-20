// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    private sealed class AudioTimer
    {
        public double Period = Never;
        public double Remaining = Never;
        public int Param;
        public void Adjust(double time, int param = 0, double repeat = Never)
        {
            Remaining = time;
            Period = repeat;
            Param = param;
        }
    }
}
