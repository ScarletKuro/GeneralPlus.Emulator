// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Audio;

public sealed partial class SpgSoundProcessor
{
    private void AdvanceTimer(AudioTimer timer, int channel)
    {
        timer.Remaining -= 1.0 / 48000;
        while (timer.Remaining <= 0)
        {
            timer.Remaining += timer.Period;
            if (channel < 0)
            {
                audio_beat_tick(0);
            }
            else
            {
                irq_tick(channel);
            }
        }
    }

    private static double FromHz(double hz)
    {
        return hz > 0 ? 1.0 / hz : Never;
    }

    private static double FromTicks(double ticks, double hz)
    {
        return ticks / hz;
    }

    private void irq_tick(int param)
    {
        if (!IsSet(Bit(m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_STATUS], param)))
        {
            m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_STATUS] =
                (ushort)(m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_STATUS] | ((1 << param)));
            m_ch_irq_cb(1);
        }
    }

    private void check_irqs(ushort changed)
    {
        if (IsSet(changed & (AUDIO_BIS_MASK | AUDIO_BIE_MASK))) // Beat IRQ
        {
            if ((m_audio_ctrl_regs[AUDIO_BEAT_COUNT] & (AUDIO_BIS_MASK | AUDIO_BIE_MASK)) ==
                (AUDIO_BIS_MASK | AUDIO_BIE_MASK))
            {

                m_irq_cb(true);
            }
            else
            {

                m_irq_cb(false);
            }
        }
    }

    private void audio_beat_tick(int param)
    {
        // The reference timer callback retains an unused parameter too.
        if (m_audio_curr_beat_base_count > 0)
        {
            m_audio_curr_beat_base_count--;
        }

        if (m_audio_curr_beat_base_count == 0)
        {

            m_audio_curr_beat_base_count = m_audio_ctrl_regs[AUDIO_BEAT_BASE_COUNT];

            ushort beat_count = (ushort)(m_audio_ctrl_regs[AUDIO_BEAT_COUNT] & AUDIO_BEAT_COUNT_MASK);

            if (beat_count > 0)
            {
                beat_count--;
                m_audio_ctrl_regs[AUDIO_BEAT_COUNT] =
                    (ushort)((m_audio_ctrl_regs[AUDIO_BEAT_COUNT] & ~AUDIO_BEAT_COUNT_MASK) | beat_count);
            }

            if (beat_count == 0)
            {
                if (IsSet(m_audio_ctrl_regs[AUDIO_BEAT_COUNT] & AUDIO_BIE_MASK))
                {

                    m_audio_ctrl_regs[AUDIO_BEAT_COUNT] |= AUDIO_BIS_MASK;
                    check_irqs(AUDIO_BIS_MASK);
                }
                else
                {
                }
            }
        }
    }
}
