// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.
// IMA state copyright Andrew Gardner, Aaron Giles. BSD terms: THIRD_PARTY_NOTICES.md.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    // A channel's rate is its 19-bit phase increment times this over 2^19.
    private const double MaximumChannelRate = 281250;

    internal void Archive(SessionArchive archive)
    {
        OutputPhase = archive.Real(OutputPhase);
        archive.Values(m_audio_regs);
        archive.Values(m_audio_phase_regs);
        archive.Values(m_audio_ctrl_regs);
        ReportIdle();
        archive.Values(m_sample_shift);
        archive.Values(m_sample_count);
        archive.Values(m_channel_rate);
        archive.Values(m_channel_rate_accum);
        archive.Values(m_rampdown_frame);
        archive.Values(m_envclk_frame);
        archive.Values(m_envelope_addr);
        m_audio_curr_beat_base_count = archive.U16(m_audio_curr_beat_base_count);
        ArchiveTimer(archive, _beat);
        LeftSample = archive.I16(LeftSample);
        RightSample = archive.I16(RightSample);
        foreach (AudioTimer timer in _channelTimers)
        {
            ArchiveTimer(archive, timer);
        }
        foreach (ImaAdpcm decoder in m_adpcm)
        {
            decoder.Archive(archive);
        }
        for (int channel = 0; channel < m_adpcm36_state.Length; channel++)
        {
            ref Adpcm36State state = ref m_adpcm36_state[channel];
            state.m_remaining = archive.U16(state.m_remaining);
            state.m_header = archive.U16(state.m_header);
            state.Previous0 = archive.I16(state.Previous0);
            state.Previous1 = archive.I16(state.Previous1);
        }
    }

    /// <summary>
    /// Whether restored timing is within what the registers can produce. Playback
    /// catches up with its timers and phases in loops, which values outside these
    /// bounds would keep running practically forever.
    /// </summary>
    internal bool ValidState()
    {
        return OutputPhase is >= 0 and < 1
            && ValidCompressorState()
            && m_channel_rate.All(rate => rate is >= 0 and < MaximumChannelRate)
            && m_channel_rate_accum.All(phase => phase is >= 0 and < 70312.5)
            && ValidTimer(_beat)
            && _channelTimers.All(ValidTimer)
            && m_adpcm.All(decoder => decoder.ValidState())
            && _upper?.ValidState() != false;
    }

    private static bool ValidTimer(AudioTimer timer)
    {
        return timer.Remaining > 0 && timer.Period > 1 / MaximumChannelRate;
    }

    private static void ArchiveTimer(SessionArchive archive, AudioTimer timer)
    {
        timer.Period = archive.Real(timer.Period);
        timer.Remaining = archive.Real(timer.Remaining);
        timer.Param = archive.I32(timer.Param);
    }
}
