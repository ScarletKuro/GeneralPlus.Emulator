// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Hardware;

static class TimingDifferentialTests
{
    public static void Run(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadUInt32() != 0x54475031)
        {
            throw new InvalidDataException("Unrecognized timing fixture format.");
        }

        Gpl951xx? machine = null;
        int operations = 0;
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
                machine = CreateMachine(reader.ReadUInt32() != 0);
                continue;
            }
            if (machine is null)
            {
                throw new InvalidDataException("Timing fixture has no initial machine.");
            }

            switch (operation)
            {
                case 2:
                    uint address = reader.ReadUInt32();
                    ushort value = (ushort)reader.ReadUInt32();
                    bool writeFailed = false;
                    try
                    {
                        machine.Bus.Write(address, value);
                    }
                    catch (InvalidOperationException)
                    {
                        writeFailed = true;
                    }
                    Compare(reader.ReadUInt32(), writeFailed ? 1UL : 0UL, $"write at {address:x4}");
                    operations++;
                    break;

                case 3:
                    uint readAddress = reader.ReadUInt32();
                    Compare(reader.ReadUInt32(), machine.Bus.Read(readAddress),
                        $"read at {readAddress:x4}, operation {operations}");
                    operations++;
                    break;

                case 4:
                    machine.Advance(reader.ReadUInt64());
                    operations++;
                    break;

                case 5:
                    machine.RunFrame();
                    operations++;
                    break;

                case 6:
                    int button = (int)reader.ReadUInt32();
                    bool down = reader.ReadUInt32() != 0;
                    int port = (int)reader.ReadUInt32();
                    int firstBit = (int)reader.ReadUInt32();
                    machine.SetButton(button, down, port, firstBit);
                    operations++;
                    break;

                case 7:
                    ulong seconds = reader.ReadUInt64();
                    bool offlineFailed = false;
                    try
                    {
                        machine.AdvanceRtcSeconds(seconds);
                    }
                    catch (ArgumentOutOfRangeException)
                    {
                        offlineFailed = true;
                    }
                    Compare(reader.ReadUInt32(), offlineFailed ? 1UL : 0UL, "offline range rejection");
                    operations++;
                    break;

                case 8:
                    machine.Cpu.VectorBase = 0x100;
                    machine.Cpu.State.Registers[0] = 0x200;
                    machine.Cpu.Flags = (ushort)reader.ReadUInt32();
                    break;

                case 9:
                    Snapshot(reader, machine, snapshots);
                    snapshots++;
                    break;

                case 10:
                    machine.Reset();
                    break;

                case 11:
                    machine.Adc[reader.ReadUInt32()] = (ushort)reader.ReadUInt32();
                    break;

                default:
                    throw new InvalidDataException($"Unknown timing fixture operation {operation}.");
            }
        }

        if (reader.BaseStream.Position != reader.BaseStream.Length || snapshots == 0)
        {
            throw new InvalidDataException("Incomplete timing fixture or trailing data.");
        }

        Console.WriteLine($"PASS: {operations} C++ cycle/peripheral operations and {snapshots} exact state/audio snapshots.");
    }

    internal static Gpl951xx CreateMachine(bool overshoot = false)
    {
        var boot = new byte[MemoryBus.BootRomSize];
        ushort[] program = overshoot ? [0x9309, 1, 0xee43] : [0xee41];
        ushort[] handler = [0x9309, 0xe060, 0xd311, 0x7a00, 0x9a98];
        WriteBoot(boot, 0x8000, program);
        WriteBoot(boot, 0x8100, handler);
        WriteBoot(boot, 0x8fff, [0x8000]);
        var machine = new Gpl951xx(boot);
        machine.Bus.Write(0x7807, 0x8009);
        return machine;
    }

    private static void WriteBoot(byte[] boot, int address, ushort[] words)
    {
        for (int i = 0; i < words.Length; i++)
        {
            int offset = (address - 0x8000 + i) * 2;
            boot[offset] = (byte)words[i];
            boot[offset + 1] = (byte)(words[i] >> 8);
        }
    }

    internal static void Snapshot(BinaryReader reader, Gpl951xx machine, int number)
    {
        string context = $"snapshot {number}";
        Compare(reader.ReadUInt64(), machine.Cycles, context + " cycles");
        Compare(reader.ReadUInt64(), machine.Instructions, context + " instructions");
        Compare(reader.ReadUInt64(), machine.RomInstructions, context + " ROM instructions");
        Compare(reader.ReadUInt64(), machine.Frames, context + " frames");
        Compare(reader.ReadUInt64(), machine.AudioWrites, context + " audio writes");
        Compare(reader.ReadUInt64(), machine.Rtc.Ticks, context + " RTC ticks");
        Compare(reader.ReadUInt32(), machine.Sleeping ? 1UL : 0UL, context + " sleeping");

        ref readonly CpuState state = ref machine.Cpu.State;
        uint[] cpu =
        [
            ..state.Registers,
            ..state.SecondaryBank,
            state.EnableIrq,
            state.EnableFiq,
            state.FirMove,
            state.Fiq,
            state.Irq,
            state.PendingInterrupts,
            state.ShiftBuffer,
            state.IrqShiftBuffer,
            state.FiqShiftBuffer,
            state.Aq,
            state.Fraction,
            state.Bank,
            state.NestedInterrupts,
            state.Priority,
            state.DivisionBit,
            state.DivisionDividend,
            state.DivisionDivisor,
            state.DivisionAccumulator,
            state.Argument0,
            state.Argument1,
            state.JumpDestination,
            (uint)state.CycleBudget,
            machine.Cpu.VectorBase
        ];
        for (int i = 0; i < cpu.Length; i++)
        {
            Compare(reader.ReadUInt32(), cpu[i], $"{context} CPU field {i}");
        }
        for (int address = 0; address < machine.Bus.Memory.Length; address++)
        {
            Compare(reader.ReadUInt32(), machine.Bus.Memory[address], $"{context} memory {address:x4}");
        }
        for (int address = 0; address < machine.Rtc.Registers.Length; address++)
        {
            Compare(reader.ReadUInt32(), machine.Rtc.Registers[address], $"{context} RTC {address:x2}");
        }
        foreach (ushort value in machine.Buttons)
        {
            Compare(reader.ReadUInt32(), value, context + " GPIO");
        }
        foreach (ushort value in machine.Adc)
        {
            Compare(reader.ReadUInt32(), value, context + " ADC");
        }

        Compare(reader.ReadUInt32(), (ulong)machine.Audio.Count, context + " sample count");
        for (int i = 0; i < machine.Audio.Count; i++)
        {
            Compare(reader.ReadUInt32(), (ushort)machine.Audio[i], $"{context} sample {i}");
        }
    }

    private static void Compare(ulong expected, ulong actual, string context)
    {
        if (expected != actual)
        {
            throw new Exception($"Timing divergence: {context}, C++={expected:x}, C#={actual:x}.");
        }
    }
}
