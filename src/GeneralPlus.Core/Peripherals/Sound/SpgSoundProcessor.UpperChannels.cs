// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Sound;

// Channels 16-31, on chips that have them. They repeat the first sixteen channels'
// registers one bank further on; volume, beat, compressor and control are shared.
public sealed partial class SpgSoundProcessor
{
    private const uint UpperRegisters = 0x100;
    private const uint UpperControls = 0x20;
    private readonly SpgSoundProcessor? _upper;

    /// <summary>Creates a processor over a machine's whole address space.</summary>
    /// <param name="memory">The address space, as one array.</param>
    /// <param name="hasUpperChannels">Whether the chip has channels 16-31.</param>
    public SpgSoundProcessor(ushort[] memory, bool hasUpperChannels)
        : this(memory)
    {
        if (hasUpperChannels)
        {
            _upper = new SpgSoundProcessor(memory)
            {
                _firstChannel = 16,
                IdleChanged = _ => ReportIdle(),
                ChannelInterrupt = _ => ChannelInterrupt?.Invoke(ChannelInterruptPending)
            };
        }
    }

    private bool IsUpperControl(uint offset)
    {
        return _upper is not null && offset is >= UpperControls and < 2 * UpperControls;
    }

    // Only a playing channel's timer runs.
    private void AdvanceChannelTimers()
    {
        if (!AnyChannelPlaying)
        {
            return;
        }
        for (int channel = 0; channel < 16; channel++)
        {
            AdvanceTimer(_channelTimers[channel], channel);
        }
    }

    /// <summary>Saves or restores channels 16-31.</summary>
    /// <param name="archive">The checkpoint.</param>
    /// <param name="stored">Whether the checkpoint has their state; if not, only their registers are known.</param>
    /// <param name="controls">Their control registers, for a checkpoint without their state.</param>
    internal void ArchiveUpperChannels(SessionArchive archive, bool stored, ReadOnlySpan<ushort> controls)
    {
        if (_upper is null)
        {
            return;
        }
        if (stored)
        {
            _upper.Archive(archive);
        }
        else if (archive.Reading)
        {
            RestoreStoppedUpperChannels(_upper, controls);
        }
    }

    // The registers were stored without playing. The channels start as stopped, which
    // lets a driver that waits for the stop flags use them for its next notes.
    private void RestoreStoppedUpperChannels(SpgSoundProcessor upper, ReadOnlySpan<ushort> controls)
    {
        upper.Reset();
        for (uint offset = 0; offset < UpperRegisters; offset++)
        {
            upper.WriteRegister(offset, m_audio_regs[UpperRegisters + offset]);
            upper.WritePhaseRegister(offset, m_audio_phase_regs[UpperRegisters + offset]);
        }
        controls.CopyTo(upper.m_audio_ctrl_regs);
        upper.m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS] = 0;
        upper.m_audio_ctrl_regs[AUDIO_CHANNEL_FIQ_STATUS] = 0;
        upper.m_audio_ctrl_regs[AUDIO_CHANNEL_STOP] = 0xffff;
        Array.Clear(m_audio_regs, (int)UpperRegisters, (int)UpperRegisters);
        Array.Clear(m_audio_phase_regs, (int)UpperRegisters, (int)UpperRegisters);
    }
}
