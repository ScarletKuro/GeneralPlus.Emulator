// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Audio;

static class SoundDifferentialTests
{
    public static void Run(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadUInt32() != 0x53475031)
        {
            throw new InvalidDataException("Unrecognized sound fixture format.");
        }

        var memory = new Dictionary<uint, ushort>();
        var reads = new List<(uint Address, ushort Value)>();
        var events = new List<uint>();
        SpgSoundProcessor? sound = null;
        int operations = 0;
        int samples = 0;
        int snapshots = 0;
        while (true)
        {
            uint operation = reader.ReadUInt32();
            if (operation == 0)
            {
                break;
            }
            if (operation == 1)
            {
                memory.Clear();
                reads.Clear();
                events.Clear();
                sound = new SpgSoundProcessor(address =>
                {
                    ushort value = memory.GetValueOrDefault(address,
                        (ushort)(((address * 73) ^ (address >> 3)) & 0xfffe));
                    reads.Add((address, value));
                    return value;
                });
                sound.BeatInterrupt = state => events.Add(0x100u | (state ? 1u : 0u));
                sound.ChannelInterrupt = state => events.Add(0x200u | (state ? 1u : 0u));
                continue;
            }
            if (sound is null)
            {
                throw new InvalidDataException("Sound fixture has no initialized engine.");
            }

            switch (operation)
            {
                case 2:
                    uint bank = reader.ReadUInt32();
                    uint offset = reader.ReadUInt32();
                    ushort value = (ushort)reader.ReadUInt32();
                    bool failed = false;
                    try
                    {
                        Write(sound, bank, offset, value);
                    }
                    catch (NotSupportedException)
                    {
                        failed = true;
                    }
                    Compare(reader.ReadUInt32(), failed ? 1u : 0u, "write rejection");
                    Effects(reader, reads, events);
                    operations++;
                    break;

                case 3:
                    uint readBank = reader.ReadUInt32();
                    uint readOffset = reader.ReadUInt32();
                    ushort actual = 0;
                    bool readFailed = false;
                    try
                    {
                        actual = Read(sound, readBank, readOffset);
                    }
                    catch (NotSupportedException)
                    {
                        readFailed = true;
                    }
                    Compare(reader.ReadUInt32(), actual, $"register {readBank}/{readOffset:x3}");
                    Compare(reader.ReadUInt32(), readFailed ? 1u : 0u, "read rejection");
                    Effects(reader, reads, events);
                    operations++;
                    break;

                case 4:
                    uint count = reader.ReadUInt32();
                    for (int i = 0; i < count; i++)
                    {
                        sound.Tick();
                        Compare(reader.ReadUInt32(), (ushort)sound.LeftSample, $"PCM pair {samples}, left");
                        Compare(reader.ReadUInt32(), (ushort)sound.RightSample, $"PCM pair {samples}, right");
                        samples++;
                    }
                    Effects(reader, reads, events);
                    operations++;
                    break;

                case 5:
                    sound.Reset();
                    Effects(reader, reads, events);
                    operations++;
                    break;

                case 6:
                    memory[reader.ReadUInt32()] = (ushort)reader.ReadUInt32();
                    break;

                case 7:
                    Snapshot(reader, sound.CaptureState(), snapshots);
                    snapshots++;
                    break;

                default:
                    throw new InvalidDataException($"Unknown sound fixture operation {operation}.");
            }
        }

        if (reader.BaseStream.Position != reader.BaseStream.Length || snapshots == 0)
        {
            throw new InvalidDataException("Incomplete sound fixture or trailing data.");
        }

        Console.WriteLine($"PASS: {operations} C++ sound operations, {samples} stereo PCM pairs, "
            + $"{snapshots} exact state snapshots and ordered reads/IRQ callbacks.");
    }

    private static void Write(SpgSoundProcessor sound, uint bank, uint offset, ushort value)
    {
        switch (bank)
        {
            case 0:
                sound.WriteRegister(offset, value);
                break;
            case 1:
                sound.WritePhaseRegister(offset, value);
                break;
            case 2:
                sound.WriteControl(offset, value);
                break;
            default:
                throw new InvalidDataException("Unknown sound register bank.");
        }
    }

    private static ushort Read(SpgSoundProcessor sound, uint bank, uint offset)
    {
        return bank switch
        {
            0 => sound.ReadRegister(offset),
            1 => sound.ReadPhaseRegister(offset),
            2 => sound.ReadControl(offset),
            _ => throw new InvalidDataException("Unknown sound register bank.")
        };
    }

    private static void Effects(BinaryReader reader, List<(uint Address, ushort Value)> reads, List<uint> events)
    {
        Compare(reader.ReadUInt32(), (uint)reads.Count, "sample-memory read count");
        foreach (var read in reads)
        {
            Compare(reader.ReadUInt32(), read.Address, "ordered sample-memory address");
            Compare(reader.ReadUInt32(), read.Value, "ordered sample-memory value");
        }
        Compare(reader.ReadUInt32(), (uint)events.Count, "IRQ callback count");
        foreach (uint value in events)
        {
            Compare(reader.ReadUInt32(), value, "ordered IRQ callback");
        }
        reads.Clear();
        events.Clear();
    }

    private static void Snapshot(BinaryReader reader, SpgSoundState state, int number)
    {
        string context = $"sound snapshot {number}";
        Words(reader, state.VoiceRegisters.Select(value => (uint)value), context + " voice");
        Words(reader, state.PhaseRegisters.Select(value => (uint)value), context + " phase");
        Words(reader, state.ControlRegisters.Select(value => (uint)value), context + " control");
        Words(reader, state.SampleShifts.Select(value => (uint)value), context + " sample shift");
        Words(reader, state.SampleCounts, context + " sample count");
        foreach (double value in state.ChannelRates)
        {
            Real(reader, value, context + " rate");
        }
        foreach (double value in state.RateAccumulators)
        {
            Real(reader, value, context + " rate accumulator");
        }
        Words(reader, state.RampdownFrames, context + " rampdown");
        Words(reader, state.EnvelopeFrames, context + " envelope frame");
        Words(reader, state.EnvelopeAddresses, context + " envelope address");
        Compare(reader.ReadUInt32(), state.BeatBaseCount, context + " beat base");
        Real(reader, state.OutputPhase, context + " output phase");
        Compare(reader.ReadUInt32(), (ushort)state.LeftSample, context + " left output");
        Compare(reader.ReadUInt32(), (ushort)state.RightSample, context + " right output");
        Timer(reader, state.BeatTimer, context);
        foreach (SoundTimerState timer in state.ChannelTimers)
        {
            Timer(reader, timer, context);
        }
        foreach (ImaSoundState decoder in state.ImaDecoders)
        {
            uint[] values = [(uint)decoder.Signal, (uint)decoder.Step, (uint)decoder.LoopSignal,
                (uint)decoder.LoopStep, decoder.Saved ? 1u : 0u];
            Words(reader, values, context + " IMA decoder");
        }
        foreach (Adpcm36SoundState decoder in state.Adpcm36Decoders)
        {
            uint[] values = [decoder.Remaining, decoder.Header, (ushort)decoder.Previous0, (ushort)decoder.Previous1];
            Words(reader, values, context + " ADPCM36 decoder");
        }
    }

    private static void Words(BinaryReader reader, IEnumerable<uint> values, string context)
    {
        int index = 0;
        foreach (uint value in values)
        {
            Compare(reader.ReadUInt32(), value, $"{context} [{index}]");
            index++;
        }
    }

    private static void Timer(BinaryReader reader, SoundTimerState timer, string context)
    {
        Real(reader, timer.Period, context + " timer period");
        Real(reader, timer.Remaining, context + " timer remaining");
        Compare(reader.ReadUInt32(), (uint)timer.Parameter, context + " timer parameter");
    }

    private static void Real(BinaryReader reader, double value, string context)
    {
        ulong expected = reader.ReadUInt64();
        ulong actual = BitConverter.DoubleToUInt64Bits(value);
        if (expected != actual)
        {
            throw new Exception($"Sound floating-point divergence: {context}, C++={expected:x16}, C#={actual:x16}.");
        }
    }

    private static void Compare(uint expected, uint actual, string context)
    {
        if (expected != actual)
        {
            throw new Exception($"Sound divergence: {context}, C++={expected:x8}, C#={actual:x8}.");
        }
    }
}
