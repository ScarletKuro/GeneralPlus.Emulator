// SPDX-License-Identifier: BSD-3-Clause
// State adapted from src/audio.hpp. Copyright Ryan Holtz, Jonathan Gevaryahu.

namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor
{
    /// <summary>Copies the register files, per-channel playback state and decoders into a detached diagnostic snapshot.</summary>
    /// <returns>A snapshot that does not alias the processor's internal arrays.</returns>
    public SpgSoundState CaptureState()
    {
        var timers = new SoundTimerState[16];
        var ima = new ImaSoundState[16];
        var adpcm36 = new Adpcm36SoundState[16];
        for (int channel = 0; channel < 16; channel++)
        {
            AudioTimer timer = _channelTimers[channel];
            timers[channel] = new SoundTimerState(timer.Period, timer.Remaining, timer.Param);
            ImaAdpcm decoder = m_adpcm[channel];
            ima[channel] = new ImaSoundState(decoder.Signal, decoder.Step, decoder.LoopSignal, decoder.LoopStep, decoder.Saved);
            Adpcm36State state = m_adpcm36_state[channel];
            adpcm36[channel] = new Adpcm36SoundState(state.m_remaining, state.m_header, state.Previous0, state.Previous1);
        }

        return new SpgSoundState(
            (ushort[])m_audio_regs.Clone(),
            (ushort[])m_audio_phase_regs.Clone(),
            (ushort[])m_audio_ctrl_regs.Clone(),
            (byte[])m_sample_shift.Clone(),
            (uint[])m_sample_count.Clone(),
            (double[])m_channel_rate.Clone(),
            (double[])m_channel_rate_accum.Clone(),
            (uint[])m_rampdown_frame.Clone(),
            (uint[])m_envclk_frame.Clone(),
            (uint[])m_envelope_addr.Clone(),
            m_audio_curr_beat_base_count,
            OutputPhase,
            LeftSample,
            RightSample,
            new SoundTimerState(_beat.Period, _beat.Remaining, _beat.Param),
            timers,
            ima,
            adpcm36);
    }
}
