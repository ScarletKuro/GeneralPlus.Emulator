// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    /// <inheritdoc/>
    public Action<bool>? IdleChanged { get; set; }

    /// <summary>Called wherever the channel status is assigned: a channel starting or stopping, reset and restore.</summary>
    private void ReportIdle()
    {
        IdleChanged?.Invoke(Idle);
    }

    private bool AnyChannelPlaying => m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] != 0;

    private bool Idle => !AnyChannelPlaying && _upper?.AnyChannelPlaying != true;

    private void start_channel(int channel)
    {
        if (IsSet(Bit(m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_ENABLE], channel)))
        {
            _channelTimers[channel].Adjust(FromHz(m_channel_rate[channel]), channel, FromHz(m_channel_rate[channel]));
        }
        else
        {
            _channelTimers[channel].Adjust(Never);
        }

        m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] = (ushort)(m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] | ((1 << channel)));
        ReportIdle();
        m_envelope_addr[channel] = get_envelope_addr(channel);
        set_envelope_count(channel, get_envelope_load(channel));

        m_adpcm[channel].Reset();
        m_sample_shift[channel] = 0;
        m_sample_count[channel] = 0;

        if (IsSet(get_adpcm36_bit(channel)))
        {
            m_adpcm36_state[channel] = default;
        }
        _recorder?.StartNote(DescribeChannel(channel));
    }

    private void stop_channel(int channel)
    {
        m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] = (ushort)(m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] & (~(1 << channel)));
        ReportIdle();
        m_audio_regs[(channel << 4) | AUDIO_MODE] =
            (ushort)(m_audio_regs[(channel << 4) | AUDIO_MODE] & (~AUDIO_ADPCM_MASK));
        m_audio_ctrl_regs[AUDIO_CHANNEL_TONE_RELEASE] =
            (ushort)(m_audio_ctrl_regs[AUDIO_CHANNEL_TONE_RELEASE] & (~(1 << channel)));
        m_audio_ctrl_regs[AUDIO_ENV_RAMP_DOWN] = (ushort)(m_audio_ctrl_regs[AUDIO_ENV_RAMP_DOWN] & (~(1 << channel)));
        _channelTimers[channel].Adjust(Never);
    }

    /// <summary>A one-shot sample reached its end marker, whatever its format: the channel stops and says so.</summary>
    /// <remarks>Drivers start the channel's next note by clearing that flag alone.</remarks>
    private void end_one_shot(int channel)
    {
        m_sample_count[channel] = 0;
        m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] |= (ushort)(1 << channel);
        stop_channel(channel);
    }

    private bool advance_channel(int channel)
    {
        m_channel_rate_accum[channel] += m_channel_rate[channel];
        uint samples_to_advance = 0;
        while (m_channel_rate_accum[channel] >= 70312.5)
        {
            m_channel_rate_accum[channel] -= 70312.5;
            samples_to_advance++;
        }

        if (!IsSet(samples_to_advance))
        {
            return true;
        }

        bool playing = true;

        for (uint sample = 0; sample < samples_to_advance; sample++)
        {
            playing = fetch_sample(channel);
            if (!IsSet(playing))
            {
                break;
            }

            if (IsSet(get_adpcm_bit(channel)))
            {
                // ADPCM mode
                m_sample_shift[channel] += 4;
                int lastWordSamples = ((m_adpcm36_state[channel].m_header >> 9) & 3) + 1;
                bool shortBlock = IsSet(get_adpcm36_bit(channel))
                    && m_adpcm36_state[channel].m_remaining == 1
                    && m_sample_shift[channel] >= lastWordSamples * 4;
                if (m_sample_shift[channel] >= 16 || shortBlock)
                {
                    m_sample_shift[channel] = 0;
                    inc_wave_addr(channel);
                    if (IsSet(get_adpcm36_bit(channel)))
                    {
                        m_adpcm36_state[channel].m_remaining--;
                    }
                }
            }
            else if (IsSet(get_16bit_bit(channel)))
            {
                // 16-bit mode
                inc_wave_addr(channel);
            }
            else
            {
                // 8-bit mode
                m_sample_shift[channel] += 8;
                if (m_sample_shift[channel] >= 16)
                {
                    m_sample_shift[channel] = 0;
                    inc_wave_addr(channel);
                }
            }
        }

        return playing;
    }

    private void loop_channel(int channel)
    {
        set_wave_addr(channel, get_loop_addr(channel));
        m_sample_shift[channel] = 0;
    }
}
