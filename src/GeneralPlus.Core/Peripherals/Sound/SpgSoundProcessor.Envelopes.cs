// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    private void audio_rampdown_tick(int channel)
    {
        byte old_edd = (byte)(get_edd(channel));
        byte new_edd = (byte)(old_edd - get_rampdown_offset(channel));
        if (new_edd > old_edd)
        {
            new_edd = 0;
        }

        if (IsSet(new_edd))
        {

            ushort channel_mask = (ushort)(channel << 4);
            m_audio_regs[channel_mask | AUDIO_ENVELOPE_DATA] =
                (ushort)(m_audio_regs[channel_mask | AUDIO_ENVELOPE_DATA] & (~AUDIO_EDD_MASK));
            m_audio_regs[channel_mask | AUDIO_ENVELOPE_DATA] =
                (ushort)(m_audio_regs[channel_mask | AUDIO_ENVELOPE_DATA] | (new_edd & AUDIO_EDD_MASK));
            m_rampdown_frame[channel] = get_rampdown_frame_count(channel);
        }
        else
        {

            ushort channel_mask = (ushort)(1 << channel);
            m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] |= channel_mask;
            stop_channel(channel);
        }
    }

    private static readonly uint[] s_rampdown_frame_counts =
        [13 * 4, 13 * 16, 13 * 64, 13 * 256, 13 * 1024, 13 * 4096, 13 * 8192, 13 * 8192];

    private static readonly uint[] s_envclk_frame_counts =
        [4, 8, 16, 32, 64, 128, 256, 512, 1024, 2048, 4096, 8192, 8192, 8192, 8192, 8192];

    private bool audio_envelope_tick(int channel)
    {
        ushort channel_mask = (ushort)(channel << 4);
        ushort new_count = get_envelope_count(channel);
        ushort curr_edd = get_edd(channel);

        bool edd_changed = false;
        if (new_count > 0)
        {
            new_count--;
            set_envelope_count(channel, new_count);
        }

        if (new_count == 0)
        {
            ushort target = get_envelope_target(channel);
            ushort new_edd = curr_edd;
            ushort inc = get_envelope_inc(channel);

            if (new_edd != target)
            {
                if (IsSet(get_envelope_sign_bit(channel)))
                {
                    new_edd -= inc;

                    if (new_edd > curr_edd)
                    {
                        new_edd = 0;
                    }
                    else if (new_edd < target)
                    {
                        new_edd = target;
                    }

                }
                else
                {
                    new_edd += inc;

                    if (new_edd >= target)
                    {
                        new_edd = target;
                    }
                }
            }

            // A channel stops when its envelope is zero, however it got there: one
            // enabled without being set up starts at zero and goes no further.
            if (new_edd == 0)
            {
                set_edd(channel, 0);
                m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] |= (ushort)(1 << channel);
                stop_channel(channel);
                return true;
            }

            if (new_edd == target)
            {

                if (IsSet(get_envelope_repeat_bit(channel)))
                {
                    ushort repeat_count = (ushort)(get_envelope_repeat_count(channel) - 1);

                    if (repeat_count == 0)
                    {
                        m_audio_regs[channel_mask | AUDIO_ENVELOPE0] = read_space(m_envelope_addr[channel]);
                        m_audio_regs[channel_mask | AUDIO_ENVELOPE1] = read_space(m_envelope_addr[channel] + 1);
                        m_audio_regs[channel_mask | AUDIO_ENVELOPE_LOOP_CTRL] =
                            read_space(m_envelope_addr[channel] + 2);
                        m_envelope_addr[channel] = get_envelope_addr(channel) + get_envelope_eaoffset(channel);
                    }
                    else
                    {
                        set_envelope_repeat_count(channel, repeat_count);
                    }
                }
                else
                {

                    m_audio_regs[channel_mask | AUDIO_ENVELOPE0] = read_space(m_envelope_addr[channel]);
                    m_audio_regs[channel_mask | AUDIO_ENVELOPE1] = read_space(m_envelope_addr[channel] + 1);

                    m_envelope_addr[channel] += 2;
                }
                new_count = get_envelope_load(channel);
                set_envelope_count(channel, new_count);
            }
            else
            {

                new_count = get_envelope_load(channel);
                set_envelope_count(channel, new_count);
            }

            set_edd(channel, (byte)new_edd);
            edd_changed = true;
        }

        return edd_changed;
    }

    private uint get_rampdown_frame_count(int channel)
    {
        return s_rampdown_frame_counts[get_rampdown_clock(channel)];
    }

    private uint get_envclk_frame_count(int channel)
    {
        return s_envclk_frame_counts[get_envelope_clock(channel)];
    }

    private uint get_envelope_clock(int channel)
    {
        return channel switch
        {
            < 4 => (uint)((m_audio_ctrl_regs[AUDIO_ENVCLK0] >> (channel << 2)) & 0x000f),
            < 8 => (uint)((m_audio_ctrl_regs[AUDIO_ENVCLK0_HIGH] >> ((channel - 4) << 2)) & 0x000f),
            < 12 => (uint)((m_audio_ctrl_regs[AUDIO_ENVCLK1] >> ((channel - 8) << 2)) & 0x000f),
            _ => (uint)((m_audio_ctrl_regs[AUDIO_ENVCLK1_HIGH] >> ((channel - 12) << 2)) & 0x000f)
        };
    }
}
