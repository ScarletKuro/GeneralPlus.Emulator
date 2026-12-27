// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private SoundRecorder? _soundRecorder;

    private SpgSoundProcessor SoundProcessor => Sound as SpgSoundProcessor
        ?? throw new NotSupportedException("Diagnostics know only the chip's own sound processor.");

    /// <summary>Records each sound source from now on, for diagnostics; null stops. It does not change what the machine does.</summary>
    /// <exception cref="NotSupportedException">The machine has another sound engine.</exception>
    public void RecordSound(SoundRecorder? recorder)
    {
        SoundProcessor.Record(recorder);
        _soundRecorder = recorder;
    }

    /// <summary>The sound channels, also those not playing, for diagnostics.</summary>
    /// <exception cref="NotSupportedException">The machine has another sound engine.</exception>
    public SoundChannel[] DescribeSoundChannels() => SoundProcessor.DescribeChannels();
}
