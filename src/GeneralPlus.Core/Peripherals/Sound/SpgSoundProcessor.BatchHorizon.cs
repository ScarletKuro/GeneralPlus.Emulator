// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Sound;

/// <summary>
/// How long sample ticks can be deferred and run as one batch with identical results.
/// </summary>
/// <remarks>
/// <para>
/// Without register writes, two things connect the sound processor to the
/// CPU. It reads memory the CPU may be changing: sample words, ADPCM36 block
/// headers and envelope tables. And the CPU may read the channel status,
/// whose bits clear when a playing channel stops on its own: a one-shot
/// fetches its end marker, a ramp-down reaches silence, or an automatic
/// envelope falls to zero. Each has a bound that needs no simulation of the
/// mix: fetch addresses advance from the wave address at the channel's rate,
/// and envelope and ramp-down clocks tick at fixed frame periods.
/// </para>
/// <para>
/// Frames are counted as calls to <see cref="sound_stream_update"/> from now,
/// starting at 1. Each bound is the first frame in which the channel might
/// read an unstable word or, when the status is observed, stop. Anything that
/// delays such an event (frames in which the channel does not advance,
/// envelope loads that turn out harmless, possible end markers that are data)
/// only makes the bound more conservative.
/// </para>
/// </remarks>
public sealed partial class SpgSoundProcessor
{
    // Sound frames per output tick: 70312.5 / 48000 = 375 / 256, exactly.
    private const long FrameStepNumerator = 375;
    private const long FrameStepDenominator = 256;

    /// <inheritdoc/>
    public int TicksSafeToBatch(int limit, bool statusObserved, StableWordReader read)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        ArgumentNullException.ThrowIfNull(read);
        // Phase in 1/256 frames, rounded up so that the tick count below stays
        // conservative even for a phase restored from elsewhere.
        long phase = (long)Math.Ceiling(OutputPhase * FrameStepDenominator);
        // Frames run by `limit` ticks: floor((phase + 375 * limit) / 256).
        long reachable = (phase + (FrameStepNumerator * limit)) / FrameStepDenominator;
        long first = reachable + 1;
        first = FirstObservableFrame(first, statusObserved, read);
        if (_upper is not null)
        {
            first = _upper.FirstObservableFrame(first, statusObserved, read);
        }
        if (first > reachable)
        {
            return limit;
        }
        // The most ticks whose frames all precede `first`: phase + 375n < 256 * first.
        long ticks = ((first * FrameStepDenominator) - phase - 1) / FrameStepNumerator;
        return (int)Math.Clamp(ticks, 0, limit);
    }

    private long FirstObservableFrame(long cap, bool statusObserved, StableWordReader read)
    {
        long first = cap;
        ushort status = m_audio_ctrl_regs[AUDIO_CHANNEL_STATUS];
        for (int channel = 0; channel < 16 && first > 1; channel++)
        {
            if (IsSet(status & (1 << channel)))
            {
                first = Math.Min(first, FirstObservableFrame(channel, first, statusObserved, read));
            }
        }
        return first;
    }

    /// <summary>
    /// The first frame, at most <paramref name="cap"/>, in which a playing
    /// channel might read an unstable word or, if the status is observed, stop.
    /// </summary>
    private long FirstObservableFrame(int channel, long cap, bool statusObserved, StableWordReader read)
    {
        int mask = 1 << channel;
        long first = cap;
        if (IsSet(m_audio_ctrl_regs[AUDIO_ENV_RAMP_DOWN] & mask))
        {
            // Ramp-down replaces envelope ticks while it is active and reads no memory.
            if (statusObserved)
            {
                first = Math.Min(first, FirstRampDownStop(channel));
            }
        }
        else if (!IsSet(m_audio_ctrl_regs[AUDIO_CHANNEL_ENV_MODE] & mask))
        {
            first = Math.Min(first, FirstEnvelopeEvent(channel, first, read));
        }
        if (get_tone_mode(channel) != 0)
        {
            first = Math.Min(first, FirstFetchEvent(channel, first, statusObserved, read));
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
        return Math.Max(m_rampdown_frame[channel], 1) + ((ticks - 1) * period);
    }

    /// <summary>
    /// Follows <see cref="audio_envelope_tick"/> while its outcome is known
    /// from registers alone, returning the first tick that could stop the
    /// channel or load an envelope from unstable memory. After a load from
    /// stable memory the next envelope is unknown, so the tick after it is
    /// assumed able to do either.
    /// </summary>
    private long FirstEnvelopeEvent(int channel, long cap, StableWordReader read)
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
            // This tick reaches a count of zero; the count is reloaded below.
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
            if (edd == 0)
            {
                return frame;
            }
            if (edd == target)
            {
                if (!repeat || (ushort)(repeatCount - 1) == 0)
                {
                    // The next envelope comes from memory: up to three words.
                    uint address = m_envelope_addr[channel];
                    for (uint word = 0; word < 3; word++)
                    {
                        if (!read(address + word, out _))
                        {
                            return frame;
                        }
                    }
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
    /// Bounds the sample fetches of a channel playing from memory. Fetches
    /// read forward from the wave address; at an end marker a one-shot stops
    /// and any other tone mode continues from the loop address. A word is
    /// treated as a possible marker if any format could read it as one.
    /// </summary>
    private long FirstFetchEvent(int channel, long cap, bool statusObserved, StableWordReader read)
    {
        double rate = m_channel_rate[channel];
        if (rate <= 0)
        {
            return long.MaxValue;
        }
        bool adpcm = IsSet(get_adpcm_bit(channel));
        bool adpcm36 = adpcm && IsSet(get_adpcm36_bit(channel));
        bool eightBit = !adpcm && !IsSet(get_16bit_bit(channel));
        bool oneShot = get_tone_mode(channel) == AUDIO_TONE_MODE_HW_ONESHOT;
        long samplesPerWord = adpcm ? 4 : eightBit ? 2 : 1;
        // Words reachable by the fetches of `cap` frames.
        long fetches = (long)Math.Ceiling((m_channel_rate_accum[channel] + (cap * rate)) / 70312.5) + 1;
        long words = Math.Min(adpcm36 ? 2 * fetches : fetches + 1, 1L << 22);

        long FrameOfWord(long index)
        {
            // The first fetch that can inspect word `index`: the current word
            // is inspected by the next fetch, and reaching a later word needs
            // all samples of each word between, except those already played.
            // An ADPCM36 block may move on every fetch, inspecting its header
            // and first data word together.
            long fetch = adpcm36
                ? (index / 2) + 1
                : index == 0 ? 1 : (samplesPerWord * (index - 1)) + 2;
            return FirstFrameReachingFetch(channel, fetch);
        }

        // Forward from the wave address: the first unstable word, and the
        // first possible marker before it.
        uint wave = get_wave_addr(channel);
        long firstMarker = -1;
        long first = cap;
        for (long index = 0; index < words; index++)
        {
            if (!read(WaveAddress(wave, index), out ushort word))
            {
                first = FrameOfWord(index);
                break;
            }
            if (firstMarker < 0 && (word == 0xffff || (eightBit && ((word & 0xff) == 0xff || (word >> 8) == 0xff))))
            {
                firstMarker = index;
                if (oneShot && statusObserved)
                {
                    return FrameOfWord(index);
                }
            }
        }
        if (firstMarker >= 0 && !oneShot)
        {
            // From the first possible marker on, fetches may also read from
            // the loop address, possibly before reaching the word above.
            uint loop = get_loop_addr(channel);
            for (long index = 0; index < words; index++)
            {
                if (!read(WaveAddress(loop, index), out _))
                {
                    return Math.Min(first, FrameOfWord(firstMarker));
                }
            }
        }
        return first;
    }

    private static uint WaveAddress(uint start, long index)
    {
        return (uint)((start + index) & 0x3fffff);
    }

    /// <summary>
    /// The first frame in which the channel can make its <paramref name="fetch"/>th
    /// fetch from now. Each frame adds the rate to the accumulator and fetches
    /// once per 70312.5 it holds; one frame of margin covers rounding in the
    /// accumulator's running sum.
    /// </summary>
    private long FirstFrameReachingFetch(int channel, long fetch)
    {
        double frames = Math.Ceiling(((fetch * 70312.5) - m_channel_rate_accum[channel]) / m_channel_rate[channel]);
        return Math.Max((long)frames - 1, 1);
    }
}
