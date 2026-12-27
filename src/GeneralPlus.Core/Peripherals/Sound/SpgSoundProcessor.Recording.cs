// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Sound;

// Channels described and recorded apart, for diagnostics.
public sealed partial class SpgSoundProcessor
{
    private SoundRecorder? _recorder;
    private int _firstChannel;

    /// <summary>Records from the next sample on; null stops.</summary>
    internal void Record(SoundRecorder? recorder)
    {
        _recorder = recorder;
        if (_upper is not null)
        {
            _upper._recorder = recorder;
        }
        if (recorder is null)
        {
            return;
        }
        foreach (SoundChannel channel in DescribeChannels().Where(channel => channel.Playing))
        {
            recorder.StartNote(channel);
        }
    }

    /// <summary>All channels of the chip, also those not playing.</summary>
    public SoundChannel[] DescribeChannels()
    {
        IEnumerable<SoundChannel> channels = Enumerable.Range(0, 16).Select(DescribeChannel);
        return [.. _upper is null ? channels : channels.Concat(_upper.DescribeChannels())];
    }

    private SoundChannel DescribeChannel(int channel)
    {
        int mask = 1 << channel;
        SoundFormat format = !IsSet(get_adpcm_bit(channel))
            ? IsSet(get_16bit_bit(channel)) ? SoundFormat.Pcm16 : SoundFormat.Pcm8
            : IsSet(get_adpcm36_bit(channel)) ? SoundFormat.Adpcm36 : SoundFormat.Adpcm;
        return new SoundChannel
        {
            Number = _firstChannel + channel,
            Playing = get_channel_status(channel),
            Format = format,
            Playback = get_tone_mode(channel) switch
            {
                0 => SoundPlayback.Software,
                AUDIO_TONE_MODE_HW_ONESHOT => SoundPlayback.Once,
                _ => SoundPlayback.Loop
            },
            Address = get_wave_addr(channel),
            LoopAddress = get_loop_addr(channel),
            Rate = m_channel_rate[channel],
            Volume = get_volume(channel),
            Pan = get_pan(channel),
            Envelope = get_edd(channel),
            AutomaticEnvelope = !IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_ENV_MODE] & mask),
            RampingDown = IsSet(m_audio_ctrl_regs[AUDIO_ENV_RAMP_DOWN] & mask)
        };
    }

    /// <summary>A mixing step that notes each channel's part: the same sum, taken a channel at a time.</summary>
    private void MixRecorded(SoundRecorder recorder, bool interpolate)
    {
        int left = 0;
        int right = 0;
        MixApart(recorder, interpolate, ref left, ref right);
        _upper?.MixApart(recorder, interpolate, ref left, ref right);
        ApplyOutputVolume(left, right);
        MixWaveInputs();

        int control = m_audio_ctrl_regs[AUDIO_CONTROL];
        double gain = get_vol_sel() switch
        {
            0 => 1.0 / 16,
            1 => 1.0 / 4,
            2 => 1,
            _ => 2
        };
        gain *= m_audio_ctrl_regs[AUDIO_MAIN_VOLUME] / 128.0;
        gain *= (control & CompressorEnabled) != 0 ? _appliedGain : 1;
        recorder.SetOutput(gain, WaveInput(AUDIO_WAVE_IN_L), WaveInput(AUDIO_WAVE_IN_R));
    }

    private void MixApart(SoundRecorder recorder, bool interpolate, ref int left, ref int right)
    {
        for (int channel = 0; channel < 16; channel++)
        {
            int leftBefore = left;
            int rightBefore = right;
            MixChannels(channel, channel + 1, interpolate, ref left, ref right);
            recorder.SetLevel(_firstChannel + channel, left - leftBefore, right - rightBefore);
        }
    }

    private int WaveInput(int register)
    {
        ushort value = m_audio_ctrl_regs[register];
        return value == 0 ? 0 : value - 0x8000;
    }
}
