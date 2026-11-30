// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Audio;

public sealed partial class SpgSoundProcessor
{
    private void sound_stream_update()
    {
        for (int i = 0; i < 1; i++)
        {
            int left_total = 0;
            int right_total = 0;

            for (int channel = 0; channel < 16; channel++)
            {
                if (!IsSet(get_channel_status(channel)))
                {
                    continue;
                }

                bool playing = advance_channel(channel);
                if (IsSet(playing))
                {
                    int sample = (short)(m_audio_regs[(channel << 4) | AUDIO_WAVE_DATA] ^ 0x8000);
                    if (!(IsSet(m_audio_ctrl_regs[AUDIO_CONTROL] & AUDIO_CONTROL_NOINT_MASK)))
                    {
                        int prev_sample = (short)(m_audio_regs[(channel << 4) | AUDIO_WAVE_DATA_PREV] ^ 0x8000);
                        short lerp_factor = (short)((m_channel_rate_accum[channel] / 70312.5) * 256.0);
                        prev_sample = (prev_sample * (0x100 - lerp_factor)) >> 8;
                        sample = (sample * lerp_factor) >> 8;
                        sample += prev_sample;
                    }

                    sample = (sample * (int)get_edd(channel)) >> 7;

                    int vol = get_volume(channel);
                    int pan = get_pan(channel);

                    int pan_left, pan_right;
                    if (pan < 0x40)
                    {
                        pan_left = 0x7f * vol;
                        pan_right = pan * 2 * vol;
                    }
                    else
                    {
                        pan_left = (0x7f - pan) * 2 * vol;
                        pan_right = 0x7f * vol;
                    }

                    left_total += ((short)sample * (short)pan_left) >> 14;
                    right_total += ((short)sample * (short)pan_right) >> 14;

                    ushort mask = (ushort)((1 << channel));
                    if (IsSet(m_audio_ctrl_regs[AUDIO_ENV_RAMP_DOWN] & mask))
                    {
                        if (m_rampdown_frame[channel] > 0)
                        {
                            m_rampdown_frame[channel]--;
                        }

                        if (m_rampdown_frame[channel] == 0)
                        {

                            audio_rampdown_tick(channel);
                        }
                    }
                    else if (!(IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_ENV_MODE] & mask)))
                    {
                        if (m_envclk_frame[channel] > 0)
                        {
                            m_envclk_frame[channel]--;
                        }

                        if (m_envclk_frame[channel] == 0)
                        {

                            audio_envelope_tick(channel);
                            m_envclk_frame[channel] = get_envclk_frame_count(channel);
                        }
                    }
                }
            }

            if (IsSet(m_audio_ctrl_regs[AUDIO_WAVE_IN_L]))
            {
                left_total += (int)(m_audio_ctrl_regs[AUDIO_WAVE_IN_L] - 0x8000);
            }

            if (IsSet(m_audio_ctrl_regs[AUDIO_WAVE_IN_R]))
            {
                right_total += (int)(m_audio_ctrl_regs[AUDIO_WAVE_IN_R] - 0x8000);
            }

            switch (get_vol_sel())
            {
            case 0: // 1/16
                left_total >>= 4;
                right_total >>= 4;
                break;
            case 1: // 1/4
            case 2: // 1
            case 3: // 2 // Both x1 and x2 clip like mad even with only 6 voices. Hack it for now.
                left_total >>= 2;
                right_total >>= 2;
                break;
            }

            int left_final = (short)((left_total * (short)m_audio_ctrl_regs[AUDIO_MAIN_VOLUME]) >> 7);
            int right_final = (short)((right_total * (short)m_audio_ctrl_regs[AUDIO_MAIN_VOLUME]) >> 7);

            LeftSample = (short)left_final;
            RightSample = (short)right_final;
        }
    }

    private ushort read_space(uint offset)
    {
        return m_space_read_cb((uint)offset);
    }

    private bool fetch_sample(int channel)
    {
        int channel_mask = (int)((uint)(channel << 4));
        m_audio_regs[channel_mask | AUDIO_WAVE_DATA_PREV] = m_audio_regs[channel_mask | AUDIO_WAVE_DATA];

        uint wave_data_reg = (uint)(channel_mask | AUDIO_WAVE_DATA);
        ushort tone_mode = get_tone_mode(channel);

        if (IsSet(get_adpcm_bit(channel)) && IsSet(get_adpcm36_bit(channel))
            && tone_mode != 0 && m_adpcm36_state[channel].m_remaining == 0)
        {
            m_adpcm36_state[channel].m_header = read_space(get_wave_addr(channel));
            if (m_adpcm36_state[channel].m_header != 0xffff)
            {
                int samples = ((m_adpcm36_state[channel].m_header >> 9) & 31) + 1;
                m_adpcm36_state[channel].m_remaining = (ushort)((samples + 3) / 4);
                m_sample_shift[channel] = 0;
                inc_wave_addr(channel);
            }
        }

        ushort raw_sample = IsSet(tone_mode) ? read_space(get_wave_addr(channel)) : m_audio_regs[wave_data_reg];

        if (IsSet(get_adpcm_bit(channel)))
        {
            // ADPCM mode
            if (tone_mode != 0 && raw_sample == 0xffff
                && (!IsSet(get_adpcm36_bit(channel)) || m_adpcm36_state[channel].m_remaining == 0))
            {
                if (tone_mode == AUDIO_TONE_MODE_HW_ONESHOT)
                {

                    m_sample_count[channel] = 0;
                    m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] =
                        (ushort)(m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] | ((1 << channel)));
                    stop_channel(channel);
                    return false;
                }
                else
                {

                    m_sample_count[channel] = 0;
                    loop_channel(channel);
                    m_audio_regs[(channel << 4) | AUDIO_MODE] =
                        (ushort)(m_audio_regs[(channel << 4) | AUDIO_MODE] & (~AUDIO_ADPCM_MASK));
                }
            }
            else
            {
                m_audio_regs[wave_data_reg] = raw_sample;
                m_audio_regs[wave_data_reg] >>= m_sample_shift[channel];
                byte adpcm_sample = (byte)(m_audio_regs[wave_data_reg] & 0x000f);
                if (IsSet(get_adpcm36_bit(channel)))
                {
                    m_audio_regs[wave_data_reg] = decode_adpcm36_nybble(channel, adpcm_sample);
                }
                else
                {
                    m_audio_regs[wave_data_reg] = (ushort)((ushort)(m_adpcm[channel].Clock(adpcm_sample)) ^ 0x8000);
                }
            }
            m_sample_count[channel]++;
        }
        else if (IsSet(get_16bit_bit(channel)))
        {
            // 16-bit mode
            if (tone_mode != 0 && raw_sample == 0xffff)
            {
                if (tone_mode == AUDIO_TONE_MODE_HW_ONESHOT)
                {

                    m_sample_count[channel] = 0;
                    stop_channel(channel);
                    return false;
                }
                else
                {

                    m_sample_count[channel] = 0;
                    loop_channel(channel);
                }
            }
            else
            {
                m_audio_regs[wave_data_reg] = raw_sample;
            }
            m_sample_count[channel]++;
        }
        else
        {
            // 8-bit mode

            if (tone_mode != 0)
            {
                if (IsSet(m_sample_shift[channel]))
                {
                    raw_sample &= 0xff00;
                }
                else
                {
                    raw_sample <<= 8;
                }

                raw_sample = (ushort)(raw_sample | (raw_sample >> 8));

                if (raw_sample == 0xffff)
                {
                    if (tone_mode == AUDIO_TONE_MODE_HW_ONESHOT)
                    {

                        m_sample_count[channel] = 0;
                        m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] =
                            (ushort)(m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] | ((1 << channel)));
                        stop_channel(channel);
                        return false;
                    }
                    else
                    {

                        m_sample_count[channel] = 0;
                        loop_channel(channel);
                    }
                }
                else
                {
                    m_audio_regs[wave_data_reg] = raw_sample;
                }
            }
            m_sample_count[channel]++;
        }

        return true;
    }
}
