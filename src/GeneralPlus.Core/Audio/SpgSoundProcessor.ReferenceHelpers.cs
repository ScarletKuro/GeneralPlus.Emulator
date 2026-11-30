// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Audio;

public sealed partial class SpgSoundProcessor
{
    // Keep the reference's inactive register helpers. The standalone C++ core
    // either never calls these or refers to them only through LOGMASKED, whose
    // macro discards its arguments. See managed/REFERENCE_AUDIT.md.
    // Audio getters
    private bool get_channel_enable(int channel)
    {
        return IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_ENABLE] & (1 << channel));
    }

    private bool get_auto_envelope_enable(int channel)
    {
        return IsSet(!get_manual_envelope_enable(channel));
    }

    private ushort get_repeat_period_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE0] & AUDIO_ENVELOPE_REPEAT_PERIOD_MASK) ? 1
                                                                                                                  : 0);
    }

    private ushort get_audio_irq_enable_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_ADDR_HIGH] & AUDIO_IRQ_EN_MASK) ? 1 : 0);
    }

    private ushort get_audio_irq_addr(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_ADDR_HIGH] & AUDIO_IRQ_ADDR_MASK) >>
                        AUDIO_IRQ_ADDR_SHIFT);
    }

    private void set_envelope_eaoffset(int channel, ushort eaoffset)
    {
        m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_LOOP_CTRL] =
            (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_LOOP_CTRL] & ~AUDIO_RAMPDOWN_OFFSET_MASK) |
                     (eaoffset & AUDIO_EAOFFSET_MASK));
    }

    // Audio ADPCM getters
    private ushort get_point_number(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_ADPCM_SEL] & AUDIO_POINT_NUMBER_MASK) >>
                        AUDIO_POINT_NUMBER_SHIFT);
    }

    private ushort get_phase_accum_high(int channel)
    {
        return (ushort)(m_audio_phase_regs[(channel << 4) | AUDIO_PHASE_ACCUM_HIGH] & AUDIO_PHASE_ACCUM_HIGH_MASK);
    }

    private ushort get_target_phase_high(int channel)
    {
        return (ushort)(m_audio_phase_regs[(channel << 4) | AUDIO_TARGET_PHASE_HIGH] & AUDIO_TARGET_PHASE_HIGH_MASK);
    }

    // Audio ADPCM getters
    private ushort get_phase_offset(int channel)
    {
        return (ushort)(m_audio_phase_regs[(channel << 4) | AUDIO_PHASE_CTRL] & AUDIO_PHASE_OFFSET_MASK);
    }

    private ushort get_phase_sign_bit(int channel)
    {
        return (ushort)((m_audio_phase_regs[(channel << 4) | AUDIO_PHASE_CTRL] & AUDIO_PHASE_SIGN_MASK) >>
                        AUDIO_PHASE_SIGN_SHIFT);
    }

    private ushort get_phase_time_step(int channel)
    {
        return (ushort)((m_audio_phase_regs[(channel << 4) | AUDIO_PHASE_CTRL] & AUDIO_PHASE_TIME_STEP_MASK) >>
                        AUDIO_PHASE_TIME_STEP_SHIFT);
    }

    private uint get_phase_accum(int channel)
    {
        return ((uint)get_phase_accum_high(channel) << 16) | m_audio_phase_regs[(channel << 4) | AUDIO_PHASE_ACCUM];
    }

    private uint get_target_phase(int channel)
    {
        return ((uint)get_target_phase_high(channel) << 16) | m_audio_phase_regs[(channel << 4) | AUDIO_TARGET_PHASE];
    }
}
