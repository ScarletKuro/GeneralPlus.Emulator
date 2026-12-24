// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    private void AdvanceTimer(AudioTimer timer, int channel)
    {
        timer.Remaining -= 1.0 / PcmFormat.SampleRate;
        while (timer.Remaining <= 0)
        {
            timer.Remaining += timer.Period;
            if (channel < 0)
            {
                audio_beat_tick();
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

    /// <summary>Whether the beat counter's flag and interrupt enable are both set.</summary>
    public bool BeatInterruptPending =>
        (m_audio_ctrl_regs[AUDIO_BEAT_COUNT] & (AUDIO_BIS_MASK | AUDIO_BIE_MASK)) == (AUDIO_BIS_MASK | AUDIO_BIE_MASK);

    /// <summary>Whether any channel's interrupt flag is set while enabled.</summary>
    public bool ChannelInterruptPending =>
        (m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_STATUS] & m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_ENABLE]) != 0
        || _upper?.ChannelInterruptPending == true;

    /// <summary>
    /// Calls to <see cref="Tick"/> before an enabled interrupt can next set its
    /// flag, rounded down but at least one; <see cref="int.MaxValue"/> when none can.
    /// </summary>
    public int TicksUntilInterrupt()
    {
        double seconds = Math.Min(SecondsUntilBeatFlag(), SecondsUntilChannelInterrupt());
        if (_upper is not null)
        {
            seconds = Math.Min(seconds, _upper.SecondsUntilChannelInterrupt());
        }
        return (int)Math.Clamp(seconds * PcmFormat.SampleRate, 1, int.MaxValue);
    }

    private double SecondsUntilChannelInterrupt()
    {
        double seconds = Never;
        int waiting = m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_ENABLE] & ~m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_STATUS];
        for (int channel = 0; waiting != 0; channel++, waiting >>= 1)
        {
            if ((waiting & 1) != 0)
            {
                seconds = Math.Min(seconds, _channelTimers[channel].Remaining);
            }
        }
        return seconds;
    }

    private double SecondsUntilBeatFlag()
    {
        ushort control = m_audio_ctrl_regs[AUDIO_BEAT_COUNT];
        if ((control & (AUDIO_BIE_MASK | AUDIO_BIS_MASK)) != AUDIO_BIE_MASK)
        {
            return Never;
        }
        int beats = Math.Max(control & AUDIO_BEAT_COUNT_MASK, 1);
        int baseCount = Math.Max((int)m_audio_ctrl_regs[AUDIO_BEAT_BASE_COUNT], 1);
        double steps = Math.Max((int)m_audio_curr_beat_base_count, 1) + (beats - 1.0) * baseCount;
        return _beat.Remaining + (steps - 1) * _beat.Period;
    }

    private void audio_beat_tick()
    {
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
            }
        }
    }
}
