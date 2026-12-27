// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private SoundRecorder? _soundRecorder;

    /// <summary>Records each sound source from now on, for diagnostics; null stops. It does not change what the machine does.</summary>
    public void RecordSound(SoundRecorder? recorder)
    {
        _sound.Record(recorder);
        _soundRecorder = recorder;
    }

    /// <summary>The sound channels, also those not playing, for diagnostics.</summary>
    public SoundChannel[] DescribeSoundChannels() => _sound.DescribeChannels();
}
