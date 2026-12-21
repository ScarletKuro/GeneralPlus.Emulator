// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    /// <summary>Reads a word from the per-channel register window (wave address, mode, pan/volume, envelope and sample data registers).</summary>
    /// <param name="offset">Word offset within the 0x200-word window.</param>
    /// <returns>The stored register value.</returns>
    public ushort ReadRegister(uint offset)
    {
        // Register storage covers the full mapped window. Read access does
        // not require the upper channels' unimplemented playback machinery.
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, 0x200u);
        return m_audio_regs[offset];
    }

    /// <summary>Reads a word from the per-channel phase register window (phase increment, phase accumulator, target phase and ramp-down clock registers).</summary>
    /// <param name="offset">Word offset within the 0x200-word window.</param>
    /// <returns>The stored register value.</returns>
    public ushort ReadPhaseRegister(uint offset)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(offset, 0x200u);
        return m_audio_phase_regs[offset];
    }

    /// <summary>Writes a word to the per-channel register window, applying the register's side effects.</summary>
    /// <param name="offset">Word offset within the 0x200-word window; offsets from 0x100 are stored without side effects.</param>
    /// <param name="value">Value to write.</param>
    public void WriteRegister(uint offset, ushort value)
    {
        ValidateRegisterOffset(offset);
        if (offset >= 0x100)
        {
            m_audio_regs[offset] = value;
            return;
        }
        audio_w((int)offset, value);
    }

    /// <summary>Writes a word to the per-channel phase register window, applying the register's side effects.</summary>
    /// <param name="offset">Word offset within the 0x200-word window; offsets from 0x100 are stored without side effects.</param>
    /// <param name="value">Value to write.</param>
    public void WritePhaseRegister(uint offset, ushort value)
    {
        ValidateRegisterOffset(offset);
        if (offset >= 0x100)
        {
            m_audio_phase_regs[offset] = value;
            return;
        }
        audio_phase_w((int)offset, value);
    }

    /// <summary>Reads a word from the global control register window (channel enable and status, beat counter, volume and interrupt registers).</summary>
    /// <param name="offset">Word offset within the 0x400-word window.</param>
    /// <returns>The stored register value.</returns>
    public ushort ReadControl(uint offset)
    {
        if (offset >= 0x400)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        return offset == AUDIO_CHANNEL_STATUS ? ReadChannelStatus() : m_audio_ctrl_regs[offset];
    }

    /// <summary>
    /// Channel status as software reads it: an enabled channel in software
    /// tone mode with a zero phase increment and zero volume can neither
    /// advance nor sound, and reads idle; every other enabled channel reads
    /// busy until it stops.
    /// </summary>
    /// <remarks>
    /// Provisional, from firmware rather than documentation: a game enables all
    /// sixteen channels at boot, configures only channel 0, and before changing
    /// scenes waits for channels 0-5 to read idle. Reporting those unconfigured
    /// channels busy, as the reference does, stalls it for ever. Other games
    /// enable software-mode channels with zero phase but a set volume and need
    /// them to read busy; only those wholly unconfigured differ.
    /// </remarks>
    private ushort ReadChannelStatus()
    {
        ushort status = m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS];
        for (int channel = 0; channel < 16; channel++)
        {
            if (get_tone_mode(channel) == 0 && get_phase(channel) == 0
                && m_audio_regs[(channel << 4) | AUDIO_PAN_VOL] == 0)
            {
                status &= (ushort)~(1 << channel);
            }
        }
        return status;
    }

    /// <summary>Writes a word to the global control register window, applying channel start/stop, status-clear and interrupt side effects.</summary>
    /// <param name="offset">Word offset within the 0x400-word window.</param>
    /// <param name="value">Value to write.</param>
    public void WriteControl(uint offset, ushort value)
    {
        if (offset >= 0x400)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        audio_ctrl_w((int)offset, value);
    }

    private static void ValidateRegisterOffset(uint offset)
    {
        if (offset >= 0x200)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }
    }

    private bool get_channel_status(int channel)
    {
        return IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] & (1 << channel));
    }

    private ushort get_vol_sel()
    {
        return (ushort)((m_audio_ctrl_regs[AUDIO_CONTROL] & AUDIO_CONTROL_VOLSEL_MASK) >> AUDIO_CONTROL_VOLSEL_SHIFT);
    }

    // Audio Mode getters
    private ushort get_wave_addr_high(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_MODE] & AUDIO_WADDR_HIGH_MASK);
    }

    private ushort get_loop_addr_high(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_MODE] & AUDIO_LADDR_HIGH_MASK) >> AUDIO_LADDR_HIGH_SHIFT);
    }

    private ushort get_tone_mode(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_MODE] & AUDIO_TONE_MODE_MASK) >> AUDIO_TONE_MODE_SHIFT);
    }

    private ushort get_16bit_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_MODE] & AUDIO_16M_MASK) ? 1 : 0);
    }

    private ushort get_adpcm_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_MODE] & AUDIO_ADPCM_MASK) ? 1 : 0);
    }

    // Audio Pan getters
    private ushort get_volume(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_PAN_VOL] & AUDIO_VOLUME_MASK);
    }

    private ushort get_pan(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_PAN_VOL] & AUDIO_PAN_MASK) >> AUDIO_PAN_SHIFT);
    }

    // Audio Envelope0 Data getters
    private ushort get_envelope_inc(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE0] & AUDIO_ENVELOPE_INC_MASK);
    }

    private ushort get_envelope_sign_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE0] & AUDIO_ENVELOPE_SIGN_MASK) ? 1 : 0);
    }

    private ushort get_envelope_target(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE0] & AUDIO_ENVELOPE_TARGET_MASK) >>
                        AUDIO_ENVELOPE_TARGET_SHIFT);
    }

    // Audio Envelope Data getters
    private ushort get_edd(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_DATA] & AUDIO_EDD_MASK);
    }

    private ushort get_envelope_count(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_DATA] & AUDIO_ENVELOPE_COUNT_MASK) >>
                        AUDIO_ENVELOPE_COUNT_SHIFT);
    }

    private void set_edd(int channel, byte edd)
    {
        m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_DATA] =
            (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_DATA] & ~AUDIO_EDD_MASK) | edd);
    }

    private void set_envelope_count(int channel, ushort count)
    {
        m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_DATA] =
            (ushort)(get_edd(channel) | (count << AUDIO_ENVELOPE_COUNT_SHIFT));
    }

    // Audio Envelope1 Data getters
    private ushort get_envelope_load(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE1] & AUDIO_ENVELOPE_LOAD_MASK);
    }

    private ushort get_envelope_repeat_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE1] & AUDIO_ENVELOPE_RPT_MASK) ? 1 : 0);
    }

    private ushort get_envelope_repeat_count(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE1] & AUDIO_ENVELOPE_RPCNT_MASK) >>
                        AUDIO_ENVELOPE_RPCNT_SHIFT);
    }

    private void set_envelope_repeat_count(int channel, ushort count)
    {
        m_audio_regs[(channel << 4) | AUDIO_ENVELOPE1] =
            (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE1] & ~AUDIO_ENVELOPE_RPCNT_MASK) |
                     ((count << AUDIO_ENVELOPE_RPCNT_SHIFT) & AUDIO_ENVELOPE_RPCNT_MASK));
    }

    // Audio Envelope Address getters
    private ushort get_envelope_addr_high(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_ADDR_HIGH] & AUDIO_EADDR_HIGH_MASK);
    }

    // Audio Envelope Loop getters
    private ushort get_envelope_eaoffset(int channel)
    {
        return (ushort)(m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_LOOP_CTRL] & AUDIO_EAOFFSET_MASK);
    }

    private ushort get_rampdown_offset(int channel)
    {
        return (ushort)((m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_LOOP_CTRL] & AUDIO_RAMPDOWN_OFFSET_MASK) >>
                        AUDIO_RAMPDOWN_OFFSET_SHIFT);
    }

    private ushort get_adpcm36_bit(int channel)
    {
        return (ushort)(IsSet(m_audio_regs[(channel << 4) | AUDIO_ADPCM_SEL] & AUDIO_ADPCM36_MASK) ? 1 : 0);
    }

    // Audio high-word getters
    private ushort get_phase_high(int channel)
    {
        return (ushort)(m_audio_phase_regs[(channel << 4) | AUDIO_PHASE_HIGH] & AUDIO_PHASE_HIGH_MASK);
    }

    private ushort get_rampdown_clock(int channel)
    {
        return (ushort)(m_audio_phase_regs[(channel << 4) | AUDIO_RAMP_DOWN_CLOCK] & AUDIO_RAMP_DOWN_CLOCK_MASK);
    }

    // Audio combined getters
    private uint get_phase(int channel)
    {
        return ((uint)get_phase_high(channel) << 16) | m_audio_phase_regs[(channel << 4) | AUDIO_PHASE];
    }

    private uint get_wave_addr(int channel)
    {
        return ((uint)get_wave_addr_high(channel) << 16) | m_audio_regs[(channel << 4) | AUDIO_WAVE_ADDR];
    }

    private uint get_loop_addr(int channel)
    {
        return ((uint)get_loop_addr_high(channel) << 16) | m_audio_regs[(channel << 4) | AUDIO_LOOP_ADDR];
    }

    private uint get_envelope_addr(int channel)
    {
        return ((uint)get_envelope_addr_high(channel) << 16) | m_audio_regs[(channel << 4) | AUDIO_ENVELOPE_ADDR];
    }

    private void inc_wave_addr(int channel)
    {
        set_wave_addr(channel, get_wave_addr(channel) + 1);
    }

    private void set_wave_addr(int channel, uint addr)
    {
        m_audio_regs[(channel << 4) | AUDIO_MODE] =
            (ushort)(m_audio_regs[(channel << 4) | AUDIO_MODE] & (~AUDIO_WADDR_HIGH_MASK));
        m_audio_regs[(channel << 4) | AUDIO_MODE] =
            (ushort)(m_audio_regs[(channel << 4) | AUDIO_MODE] | ((addr >> 16) & AUDIO_WADDR_HIGH_MASK));
        m_audio_regs[(channel << 4) | AUDIO_WAVE_ADDR] = (ushort)(addr & 0xffff);
    }

    private void audio_ctrl_w(int offset, ushort data)
    {
        switch (offset)
        {
        case AUDIO_CHANNEL_ENABLE: {

            ushort old = m_audio_ctrl_regs[offset];
            m_audio_ctrl_regs[offset] = data;
            ushort changed = (ushort)(old ^ m_audio_ctrl_regs[offset]);
            for (int channel_bit = 0; channel_bit < 16; channel_bit++)
            {
                ushort mask = (ushort)(1 << channel_bit);
                if (!(IsSet(changed & mask)))
                {
                    continue;
                }

                if (IsSet(data & mask))
                {

                    if (IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] & mask))
                    {
                        continue;
                    }

                    if (!(IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] & mask)))
                    {

                        start_channel(channel_bit);
                    }
                }
                else
                {

                    if (IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] & mask))
                    {
                        // Drivers silence a voice here, then enable all channels again and
                        // start notes by clearing stop flags alone: without the flag, the
                        // silenced voice would restart and never become idle.
                        m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] |= mask;
                        stop_channel(channel_bit);
                    }
                }
            }
            break;
        }

        case AUDIO_MAIN_VOLUME:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_MAIN_VOLUME_MASK);
            break;

        case AUDIO_CHANNEL_FIQ_ENABLE:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CHANNEL_FIQ_ENABLE_MASK);
            break;

        case AUDIO_CHANNEL_FIQ_STATUS:

            // machine().debug_break();
            m_audio_ctrl_regs[offset] = (ushort)(m_audio_ctrl_regs[offset] & (~(data & AUDIO_CHANNEL_FIQ_STATUS_MASK)));
            if (!IsSet(m_audio_ctrl_regs[offset]))
            {
                m_ch_irq_cb(0);
            }
            break;

        case AUDIO_BEAT_BASE_COUNT:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_BEAT_BASE_COUNT_MASK);
            m_audio_curr_beat_base_count = m_audio_ctrl_regs[offset];
            break;

        case AUDIO_BEAT_COUNT: {

            ushort old = m_audio_ctrl_regs[offset];
            m_audio_ctrl_regs[offset] = (ushort)(m_audio_ctrl_regs[offset] & (~(data & AUDIO_BIS_MASK)));
            m_audio_ctrl_regs[offset] &= AUDIO_BIS_MASK;
            m_audio_ctrl_regs[offset] = (ushort)(m_audio_ctrl_regs[offset] | (data & ~AUDIO_BIS_MASK));
            ushort changed = (ushort)(old ^ m_audio_ctrl_regs[offset]);
            if (IsSet(changed & (AUDIO_BIS_MASK | AUDIO_BIE_MASK)))
            {

                check_irqs((ushort)(changed & (AUDIO_BIS_MASK | AUDIO_BIE_MASK)));
            }
            break;
        }

        case AUDIO_ENVCLK0:
        case AUDIO_ENVCLK1: {

            ushort old = m_audio_ctrl_regs[offset];
            m_audio_ctrl_regs[offset] = data;
            ushort changed = (ushort)(old ^ m_audio_ctrl_regs[offset]);

            if (!IsSet(changed))
            {
                break;
            }

            byte channel_offset = (byte)(offset == AUDIO_ENVCLK0 ? 0 : 8);
            for (byte channel_bit = 0; channel_bit < 4; channel_bit++)
            {
                byte shift = (byte)(channel_bit << 2);
                ushort mask = (ushort)(0x0f << shift);
                if (IsSet(changed & mask))
                {
                    m_envclk_frame[channel_bit + channel_offset] = get_envclk_frame_count(channel_bit + channel_offset);
                }
            }
            break;
        }

        case AUDIO_ENVCLK0_HIGH:
        case AUDIO_ENVCLK1_HIGH: {

            ushort old = m_audio_ctrl_regs[offset];
            m_audio_ctrl_regs[offset] = data;
            ushort changed = (ushort)(old ^ m_audio_ctrl_regs[offset]);
            if (!IsSet(changed))
            {
                break;
            }

            byte channel_offset = (byte)(offset == AUDIO_ENVCLK0_HIGH ? 0 : 8);
            for (byte channel_bit = 0; channel_bit < 4; channel_bit++)
            {
                byte shift = (byte)(channel_bit << 2);
                ushort mask = (ushort)(0x0f << shift);
                if (IsSet(changed & mask))
                {
                    m_envclk_frame[channel_bit + channel_offset + 4] =
                        get_envclk_frame_count(channel_bit + channel_offset);
                }
            }
            break;
        }

        case AUDIO_ENV_RAMP_DOWN: {

            ushort old = m_audio_ctrl_regs[offset];
            m_audio_ctrl_regs[offset] =
                (ushort)((data & AUDIO_ENV_RAMP_DOWN_MASK) & m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS]);
            ushort changed = (ushort)(old ^ m_audio_ctrl_regs[offset]);
            if (!IsSet(changed))
            {
                break;
            }

            for (int channel_bit = 0; channel_bit < 16; channel_bit++)
            {
                ushort mask = (ushort)(1 << channel_bit);
                if ((IsSet(changed & mask)) && (IsSet(data & mask)))
                {
                    m_rampdown_frame[channel_bit] = get_rampdown_frame_count(channel_bit);
                }
            }
            break;
        }

        case AUDIO_CHANNEL_STOP: {

            ushort old = m_audio_ctrl_regs[offset];
            m_audio_ctrl_regs[offset] = (ushort)(m_audio_ctrl_regs[offset] & (~data));
            ushort changed = (ushort)(old ^ m_audio_ctrl_regs[offset]);
            for (int channel_bit = 0; channel_bit < 16; channel_bit++)
            {
                ushort mask = (ushort)(1 << channel_bit);
                if (!(IsSet(changed & mask)))
                {
                    continue;
                }

                if (!(IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_ENABLE] & mask)))
                {
                    continue;
                }

                if (!(IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] & mask)))
                {

                    start_channel(channel_bit);
                }
            }
            break;
        }

        case AUDIO_CHANNEL_ZERO_CROSS:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CHANNEL_ZERO_CROSS_MASK);
            break;

        case AUDIO_CONTROL:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CONTROL_MASK);
            break;

        case AUDIO_COMPRESS_CTRL:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_CHANNEL_STATUS:

            break;

        case AUDIO_WAVE_IN_L:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_WAVE_IN_R:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_WAVE_OUT_L:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_WAVE_OUT_R:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_CHANNEL_REPEAT:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CHANNEL_REPEAT_MASK);
            break;

        case AUDIO_CHANNEL_ENV_MODE:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CHANNEL_ENV_MODE_MASK);
            break;

        case AUDIO_CHANNEL_TONE_RELEASE:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CHANNEL_TONE_RELEASE_MASK);
            break;

        case AUDIO_CHANNEL_ENV_IRQ:

            m_audio_ctrl_regs[offset] = (ushort)(m_audio_ctrl_regs[offset] & (~data & AUDIO_CHANNEL_ENV_IRQ_MASK));
            break;

        case AUDIO_CHANNEL_PITCH_BEND:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_CHANNEL_PITCH_BEND_MASK);
            break;

        case AUDIO_SOFT_PHASE:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_ATTACK_RELEASE:

            m_audio_ctrl_regs[offset] = data;
            break;

        case AUDIO_EQ_CUTOFF10:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_EQ_CUTOFF10_MASK);
            break;

        case AUDIO_EQ_CUTOFF32:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_EQ_CUTOFF32_MASK);
            break;

        case AUDIO_EQ_GAIN10:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_EQ_GAIN10_MASK);
            break;

        case AUDIO_EQ_GAIN32:

            m_audio_ctrl_regs[offset] = (ushort)(data & AUDIO_EQ_GAIN32_MASK);
            break;

        default:
            m_audio_ctrl_regs[offset] = data;

            break;
        }
    }

    private void audio_phase_w(int offset, ushort data)
    {
        if (offset >= 0x100)
        {
            throw new NotSupportedException("SPU channels 16-31 are not implemented");
        }

        int channel = (offset & 0x01f0) >> 4;

        switch (offset & AUDIO_CHAN_OFFSET_MASK)
        {
        case AUDIO_PHASE_HIGH:
            m_audio_phase_regs[offset] = (ushort)(data & AUDIO_PHASE_HIGH_MASK);
            m_channel_rate[channel] = get_phase(channel) * 140625.0 * 2.0 / (1 << 19);
            m_channel_rate_accum[channel] = 0.0;

            break;

        case AUDIO_PHASE_ACCUM_HIGH:
            m_audio_phase_regs[offset] = (ushort)(data & AUDIO_PHASE_ACCUM_HIGH_MASK);

            break;

        case AUDIO_TARGET_PHASE_HIGH:
            m_audio_phase_regs[offset] = (ushort)(data & AUDIO_TARGET_PHASE_HIGH_MASK);

            break;

        case AUDIO_RAMP_DOWN_CLOCK:
            m_audio_phase_regs[offset] = (ushort)(data & AUDIO_RAMP_DOWN_CLOCK_MASK);

            break;

        case AUDIO_PHASE:
            m_audio_phase_regs[offset] = data;
            m_channel_rate[channel] = get_phase(channel) * 140625.0 * 2.0 / (1 << 19);
            m_channel_rate_accum[channel] = 0.0;

            break;

        case AUDIO_PHASE_ACCUM:
            m_audio_phase_regs[offset] = data;

            break;

        case AUDIO_TARGET_PHASE:
            m_audio_phase_regs[offset] = data;

            break;

        case AUDIO_PHASE_CTRL:
            m_audio_phase_regs[offset] = data;

            break;

        default:
            m_audio_phase_regs[offset] = data;

            break;
        }
    }

    private void audio_w(int offset, ushort data)
    {
        if (offset >= 0x100)
        {
            throw new NotSupportedException("SPU channels 16-31 are not implemented");
        }

        m_audio_regs[offset] = (offset & AUDIO_CHAN_OFFSET_MASK) switch
        {
            AUDIO_WAVE_ADDR => data,
            AUDIO_MODE => data,
            AUDIO_LOOP_ADDR => data,
            AUDIO_PAN_VOL => (ushort)(data & AUDIO_PAN_VOL_MASK),
            AUDIO_ENVELOPE0 => data,
            AUDIO_ENVELOPE_DATA => (ushort)(data & AUDIO_ENVELOPE_DATA_MASK),
            AUDIO_ENVELOPE1 => data,
            AUDIO_ENVELOPE_ADDR_HIGH => data,
            AUDIO_ENVELOPE_ADDR => data,
            AUDIO_WAVE_DATA_PREV => data,
            AUDIO_ENVELOPE_LOOP_CTRL => data,
            AUDIO_WAVE_DATA => data,
            AUDIO_ADPCM_SEL => (ushort)(data & AUDIO_ADPCM_SEL_MASK),
            _ => data
        };
    }
}
