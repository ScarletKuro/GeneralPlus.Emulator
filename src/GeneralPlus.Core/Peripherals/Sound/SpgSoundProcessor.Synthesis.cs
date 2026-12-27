// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    private void sound_stream_update()
    {
        bool interpolate = !IsSet(m_audio_ctrl_regs[AUDIO_CONTROL] & AUDIO_CONTROL_NOINT_MASK);
        if (_recorder is not null)
        {
            MixRecorded(_recorder, interpolate);
            return;
        }
        int left_total = 0;
        int right_total = 0;
        MixChannels(0, 16, interpolate, ref left_total, ref right_total);
        _upper?.MixChannels(0, 16, interpolate, ref left_total, ref right_total);
        ApplyOutputVolume(left_total, right_total);
        MixWaveInputs();
    }

    private void MixChannels(int first, int end, bool interpolate, ref int left_total, ref int right_total)
    {
        if (!AnyChannelPlaying)
        {
            return;
        }
        for (int channel = first; channel < end; channel++)
        {
            if (!IsSet(get_channel_status(channel)))
            {
                continue;
            }

            bool playing = advance_channel(channel);
            if (IsSet(playing))
            {
                int sample = (short)(m_audio_regs[(channel << 4) | AUDIO_WAVE_DATA] ^ 0x8000);
                if (interpolate)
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
    }

    /// <summary>Adds the software channel, which joins the output directly, past every volume.</summary>
    private void MixWaveInputs()
    {
        ushort left = m_audio_ctrl_regs[AUDIO_WAVE_IN_L];
        ushort right = m_audio_ctrl_regs[AUDIO_WAVE_IN_R];
        if (left != 0)
        {
            LeftSample = (short)Math.Clamp(LeftSample + left - 0x8000, short.MinValue, short.MaxValue);
        }
        if (right != 0)
        {
            RightSample = (short)Math.Clamp(RightSample + right - 0x8000, short.MinValue, short.MaxValue);
        }
    }

    private ushort read_space(uint offset)
    {
        return _memory is not null ? FlatMemory.Read(_memory, offset) : m_space_read_cb(offset);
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
                    end_one_shot(channel);
                    return false;
                }

                m_sample_count[channel] = 0;
                loop_channel(channel);
                m_audio_regs[(channel << 4) | AUDIO_MODE] =
                    (ushort)(m_audio_regs[(channel << 4) | AUDIO_MODE] & (~AUDIO_ADPCM_MASK));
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
                    end_one_shot(channel);
                    return false;
                }

                m_sample_count[channel] = 0;
                loop_channel(channel);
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
                        end_one_shot(channel);
                        return false;
                    }

                    m_sample_count[channel] = 0;
                    loop_channel(channel);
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
