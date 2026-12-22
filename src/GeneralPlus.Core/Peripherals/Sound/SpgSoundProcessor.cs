// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/audio.cpp and src/audio.hpp.
// Copyright Ryan Holtz, Jonathan Gevaryahu. BSD terms: THIRD_PARTY_NOTICES.md.
using GeneralPlus.Core.Machine;
namespace GeneralPlus.Core.Peripherals.Sound;

public sealed partial class SpgSoundProcessor : ISoundProcessor
{
    private readonly Func<uint, ushort> m_space_read_cb;
    // The whole address space, on a machine that keeps it in one array: a
    // delegate call per sample word is costly under WebAssembly.
    private readonly ushort[]? _memory;
    private readonly ushort[] m_audio_regs = new ushort[0x200];
    private readonly ushort[] m_audio_phase_regs = new ushort[0x200];
    private readonly ushort[] m_audio_ctrl_regs = new ushort[0x400];
    private readonly byte[] m_sample_shift = new byte[16];
    private readonly uint[] m_sample_count = new uint[16];
    private readonly double[] m_channel_rate = new double[16];
    private readonly double[] m_channel_rate_accum = new double[16];
    private readonly uint[] m_rampdown_frame = new uint[16];
    private readonly uint[] m_envclk_frame = new uint[16];
    private readonly uint[] m_envelope_addr = new uint[16];
    private ushort m_audio_curr_beat_base_count;
    private readonly ImaAdpcm[] m_adpcm = new ImaAdpcm[16];
    private readonly Adpcm36State[] m_adpcm36_state = new Adpcm36State[16];
    private readonly AudioTimer _beat = new();
    private readonly AudioTimer[] _channelTimers = new AudioTimer[16];
    private const double Never = 1e99;

    /// <summary>Most recent mixed left-channel output sample.</summary>
    public short LeftSample { get; private set; }
    /// <summary>Most recent mixed right-channel output sample.</summary>
    public short RightSample { get; private set; }
    /// <summary>Fractional progress, in internal sample periods, towards the next 70.3125 kHz SPU mixing step.</summary>
    public double OutputPhase { get; private set; }
    /// <summary>Invoked with the new request level when the beat-counter interrupt is asserted or cleared.</summary>
    public Action<bool>? BeatInterrupt { get; set; }
    /// <summary>Invoked with <see langword="true"/> when a channel timer sets that channel's FIQ status bit.</summary>
    public Action<bool>? ChannelInterrupt { get; set; }

    /// <summary>Creates a sound processor in its reset state.</summary>
    /// <param name="read">Reads a sample, ADPCM header or envelope word from the system address space during playback.</param>
    public SpgSoundProcessor(Func<uint, ushort> read)
    {
        m_space_read_cb = read ?? throw new ArgumentNullException(nameof(read));
        for (int channel = 0; channel < 16; channel++)
        {
            m_adpcm[channel] = new ImaAdpcm();
            _channelTimers[channel] = new AudioTimer();
        }

        Reset();
    }

    /// <summary>Creates a sound processor in its reset state that reads samples straight from an array.</summary>
    /// <param name="memory">The whole address space; its length is a power of two, at which addresses wrap.</param>
    public SpgSoundProcessor(ushort[] memory)
        : this(FlatMemory.Reader(memory))
    {
        _memory = memory;
    }

    /// <summary>Resets the SPU registers, timers and output phase; decoder history and the last output samples are kept.</summary>
    public void Reset()
    {
        // Match Machine::reset: register reset plus output phase reset. Decoder
        // history and the last output samples survive until playback updates them.
        ResetRegisters();
        OutputPhase = 0;
    }

    /// <summary>Advances the SPU by one 48 kHz host sample clock, running the beat and channel timers and any due 70.3125 kHz mixing steps.</summary>
    public void Tick()
    {
        AdvanceTimer(_beat, -1);
        for (int channel = 0; channel < 16; channel++)
        {
            AdvanceTimer(_channelTimers[channel], channel);
        }
        OutputPhase += 70312.5 / PcmFormat.SampleRate;
        while (OutputPhase >= 1)
        {
            sound_stream_update();
            OutputPhase -= 1;
        }
    }

    private void m_irq_cb(bool state)
    {
        BeatInterrupt?.Invoke(state);
    }

    private void m_ch_irq_cb(int state)
    {
        ChannelInterrupt?.Invoke(state != 0);
    }

    private static uint Bit(int value, int bit)
    {
        return ((uint)value >> bit) & 1;
    }

    private static bool IsSet(int value)
    {
        return value != 0;
    }

    private static bool IsSet(uint value)
    {
        return value != 0;
    }

    private static bool IsSet(bool value)
    {
        return value;
    }

    private void ResetRegisters()
    {
        Array.Clear(m_audio_regs);
        Array.Clear(m_audio_phase_regs);
        Array.Clear(m_audio_ctrl_regs);

        Array.Clear(m_sample_shift);
        Array.Clear(m_sample_count);
        Array.Clear(m_channel_rate);
        Array.Clear(m_channel_rate_accum);
        Array.Clear(m_rampdown_frame);
        // C++ uses memset(..., 4, ...), filling every byte rather than each integer.
        Array.Fill(m_envclk_frame, 0x04040404u);
        Array.Clear(m_envelope_addr);
        m_audio_curr_beat_base_count = 0;

        m_audio_ctrl_regs[AUDIO_CHANNEL_REPEAT] = 0x3f;
        m_audio_ctrl_regs[AUDIO_CHANNEL_ENV_MODE] = 0x3f;

        _beat.Adjust(FromTicks(4, 281250), 0, FromTicks(4, 281250));

        for (int i = 0; i < 16; i++)
        {
            _channelTimers[i].Adjust(Never);
        }
    }
}
