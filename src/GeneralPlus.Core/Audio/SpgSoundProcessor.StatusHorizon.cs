// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Core.Audio;

/// <summary>
/// A lower bound on when the channel status register can next change.
/// </summary>
/// <remarks>
/// <para>
/// Without register writes, a status bit only changes when its playing
/// channel stops inside <see cref="sound_stream_update"/>: a one-shot sample
/// fetches its end marker, a ramp-down reaches silence, or an automatic
/// envelope falls to zero. Each has a cheap bound that needs no simulation
/// of the mix: end markers are searched in sample memory ahead of the wave
/// address, and envelope and ramp-down clocks advance at fixed frame periods.
/// </para>
/// <para>
/// Frames are counted as calls to <see cref="sound_stream_update"/> from now,
/// starting at 1. Each bound is the first frame during which the channel
/// might stop; anything that makes a stop later (frames in which the channel
/// does not advance, envelope loads that turn out not to stop) only makes the
/// bound more conservative.
/// </para>
/// </remarks>
public sealed partial class SpgSoundProcessor
{
    // Sound frames per output tick: 70312.5 / 48000 = 375 / 256, exactly.
    private const long FrameStepNumerator = 375;
    private const long FrameStepDenominator = 256;

    /// <inheritdoc/>
    public int TicksWithStableStatus(int limit, StableWordReader read)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentNullException.ThrowIfNull(read);
        // Phase in 1/256 frames, rounded up so that the tick count below stays
        // conservative even for a phase restored from elsewhere.
        long phase = (long)Math.Ceiling(OutputPhase * FrameStepDenominator);
        // Frames run by `limit` ticks: floor((phase + 375 * limit) / 256).
        long reachable = (phase + FrameStepNumerator * limit) / FrameStepDenominator;
        long first = reachable + 1;
        ushort status = m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS];
        for (int channel = 0; channel < 16 && first > 1; channel++)
        {
            if (IsSet(status & (1 << channel)))
            {
                first = Math.Min(first, FirstFrameChannelMayStop(channel, first, read));
            }
        }
        if (first > reachable)
        {
            return limit;
        }
        // The most ticks whose frames all precede `first`: phase + 375n < 256 * first.
        long ticks = (first * FrameStepDenominator - phase - 1) / FrameStepNumerator;
        return (int)Math.Clamp(ticks, 0, limit);
    }

    /// <summary>The first frame, at most <paramref name="cap"/>, during which a playing channel might stop.</summary>
    private long FirstFrameChannelMayStop(int channel, long cap, StableWordReader read)
    {
        int mask = 1 << channel;
        long first = cap;
        if (IsSet(m_audio_ctrl_regs[AUDIO_ENV_RAMP_DOWN] & mask))
        {
            // Ramp-down replaces envelope ticks while it is active.
            first = Math.Min(first, FirstRampDownStop(channel));
        }
        else if (!IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_ENV_MODE] & mask))
        {
            first = Math.Min(first, FirstEnvelopeStop(channel, first));
        }
        if (get_tone_mode(channel) == AUDIO_TONE_MODE_HW_ONESHOT)
        {
            first = Math.Min(first, FirstEndMarkerFetch(channel, first, read));
        }
        return first;
    }

    /// <summary>
    /// A ramp-down tick lowers the envelope by a fixed offset and stops the
    /// channel when it reaches zero; ticks come every ramp-down period.
    /// </summary>
    private long FirstRampDownStop(int channel)
    {
        int edd = get_edd(channel);
        int offset = get_rampdown_offset(channel);
        long ticks;
        if (edd == 0)
        {
            ticks = 1;
        }
        else if (offset == 0)
        {
            return long.MaxValue;
        }
        else
        {
            ticks = (edd + offset - 1) / offset;
        }
        long period = get_rampdown_frame_count(channel);
        return Math.Max(m_rampdown_frame[channel], 1) + (ticks - 1) * period;
    }

    /// <summary>
    /// Follows <see cref="audio_envelope_tick"/> while its outcome is known
    /// from registers alone, returning the first tick that could stop the
    /// channel. A tick that loads the next envelope from memory ends the walk:
    /// the tick after it is assumed able to stop.
    /// </summary>
    private long FirstEnvelopeStop(int channel, long cap)
    {
        long period = get_envclk_frame_count(channel);
        long frame = Math.Max(m_envclk_frame[channel], 1);
        int count = get_envelope_count(channel);
        int edd = get_edd(channel);
        int target = get_envelope_target(channel);
        int increment = get_envelope_inc(channel);
        bool decreasing = IsSet(get_envelope_sign_bit(channel));
        bool repeat = IsSet(get_envelope_repeat_bit(channel));
        int repeatCount = get_envelope_repeat_count(channel);
        int load = get_envelope_load(channel);
        while (frame < cap)
        {
            if (count > 1)
            {
                // Ticks that only count down.
                frame += (count - 1) * period;
                count = 1;
                continue;
            }
            // This tick reaches a count of zero.
            count = 0;
            if (edd != target)
            {
                if (decreasing)
                {
                    if (increment >= edd)
                    {
                        return frame;
                    }
                    edd = Math.Max(edd - increment, target);
                }
                else
                {
                    edd = Math.Min(edd + increment, target);
                }
            }
            if (edd == target)
            {
                if (!repeat || (ushort)(repeatCount - 1) == 0)
                {
                    // The next envelope comes from memory.
                    return frame + period;
                }
                repeatCount = (repeatCount - 1) & (AUDIO_ENVELOPE_RPCNT_MASK >> AUDIO_ENVELOPE_RPCNT_SHIFT);
            }
            count = load;
            frame += period;
        }
        return cap;
    }

    /// <summary>
    /// A one-shot stops when a fetch reads its end marker. The wave address
    /// moves on after every sample of 16-bit data, every second of 8-bit data
    /// and every fourth of ADPCM; an ADPCM36 block may move it on every fetch
    /// and inspect its header and first data word together. The channel's
    /// phase accumulator then gives the first frame that can reach a fetch.
    /// </summary>
    private long FirstEndMarkerFetch(int channel, long cap, StableWordReader read)
    {
        double rate = m_channel_rate[channel];
        if (rate <= 0)
        {
            return long.MaxValue;
        }
        bool adpcm = IsSet(get_adpcm_bit(channel));
        bool adpcm36 = adpcm && IsSet(get_adpcm36_bit(channel));
        bool eightBit = !adpcm && !IsSet(get_16bit_bit(channel));
        long samplesPerWord = adpcm ? 4 : eightBit ? 2 : 1;
        uint address = get_wave_addr(channel);
        // Words reachable by the fetches of `cap` frames.
        long fetches = (long)Math.Ceiling((m_channel_rate_accum[channel] + cap * rate) / 70312.5) + 1;
        long words = Math.Min(adpcm36 ? 2 * fetches : fetches + 1, 1L << 22);
        for (long index = 0; index < words; index++)
        {
            uint wordAddress = (uint)((address + index) & 0x3fffff);
            if (read(wordAddress, out ushort word)
                && word != 0xffff
                && !(eightBit && ((word & 0xff) == 0xff || (word >> 8) == 0xff)))
            {
                continue;
            }
            // The first fetch that can inspect word `index`: the current word
            // is inspected by the next fetch, and reaching a later word needs
            // all samples of each word between, except those already played.
            long fetch = adpcm36
                ? index / 2 + 1
                : index == 0 ? 1 : samplesPerWord * (index - 1) + 2;
            return FirstFrameReachingFetch(channel, fetch);
        }
        return cap;
    }

    /// <summary>
    /// The first frame in which the channel can make its <paramref name="fetch"/>th
    /// fetch from now. Each frame adds the rate to the accumulator and fetches
    /// once per 70312.5 it holds; one frame of margin covers rounding in the
    /// accumulator's running sum.
    /// </summary>
    private long FirstFrameReachingFetch(int channel, long fetch)
    {
        double frames = Math.Ceiling((fetch * 70312.5 - m_channel_rate_accum[channel]) / m_channel_rate[channel]);
        return Math.Max((long)frames - 1, 1);
    }
}
