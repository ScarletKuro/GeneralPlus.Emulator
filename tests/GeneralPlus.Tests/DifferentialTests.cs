// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Audio;

static partial class DifferentialTests
{

    public static void Run(string path)
    {
        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadUInt32() != 0x47504e31 || reader.ReadUInt32() != 525464)
        {
            throw new InvalidDataException("Unrecognized reference fixture format.");
        }

        for (uint seed = 0; seed < 4; seed++)
        {
            for (uint op = 0; op < 65536; op++)
            {
                Compare(reader, seed, (ushort)op, 0x1234);
            }
        }

        for (uint seed = 0; seed < 4; seed++)
        {
            for (uint immediate = 0; immediate < 65536; immediate++)
            {
                Compare(reader, seed, 0xff80, (ushort)immediate);
            }
        }

        ushort[] boundaries = [0, 1, 2, 0x7fff, 0x8000, 0xfffe, 0xffff];
        foreach (ushort a in boundaries)
        {
            foreach (ushort b in boundaries)
            {
                foreach (uint alu in new uint[] { 0, 1, 2, 3, 4, 6, 8, 9, 10, 11, 12, 13 })
                {
                    foreach (uint carry in new uint[] { 0, 0x40 })
                    {
                        Compare(reader, 0, (ushort)((alu << 12) | 0x309), b, a, carry);
                    }
                }
            }
        }

        Console.WriteLine("PASS: 524792 defined CPU cases; 672 undefined C++ register-list cases excluded.");
        var adpcm = new ImaAdpcm();
        for (uint i = 0; i < 65536; i++)
        {
            if (i % 997 == 0)
            {
                adpcm.Reset();
            }

            if (i % 89 == 0)
            {
                adpcm.Save();
            }

            if (i % 127 == 0)
            {
                adpcm.Restore();
            }

            uint[] actual =
            [
                (ushort)adpcm.Clock((byte)((i * 73) ^ (i >> 3))),
                (uint)adpcm.Signal,
                (uint)adpcm.Step,
                (uint)adpcm.LoopSignal,
                (uint)adpcm.LoopStep,
                adpcm.Saved ? 1u : 0u
            ];
            foreach (uint value in actual)
            {
                if (reader.ReadUInt32() != value)
                {
                    throw new Exception($"ADPCM divergence at step {i}.");
                }
            }
        }
        if (reader.BaseStream.Position != reader.BaseStream.Length)
        {
            throw new InvalidDataException("Trailing reference data.");
        }

        Console.WriteLine("PASS: 65536 ADPCM steps, including reset, loop save and restore.");
    }

    private static void Compare(BinaryReader reader, uint seed, ushort opcode, ushort immediate,
        uint operand = uint.MaxValue, uint status = uint.MaxValue)
    {
        if ((opcode >> 12) == 13 && ((opcode >> 6) & 7) == 2 && ((opcode >> 3) & 7) > ((opcode >> 9) & 7) + 1)
        {
            if (reader.ReadUInt32() != uint.MaxValue)
            {
                throw new InvalidDataException("Missing undefined register-list marker.");
            }

            return;
        }
        var bus = new Bus();
        var cpu = new UnspCpu(bus);
        cpu.InterruptAcknowledged = line =>
        {
            bus.Mix(2);
            bus.Mix((uint)line);
        };
        ref CpuState s = ref cpu.State;
        for (int i = 0; i < CpuRegisters.Length; i++)
        {
            s.Registers[i] = (ushort)(0x9e37u * (uint)(i + 1) * (seed + 1));
        }

        for (int i = 0; i < CpuRegisterBank.Length; i++)
        {
            s.SecondaryBank[i] = (ushort)(0x1234u * (uint)(i + 1) * (seed + 1));
        }

        s.Registers[0] = 0x200;
        s.Registers[6] = seed * 0x5440;
        s.Registers[7] = 0x8000;
        if (operand != uint.MaxValue)
        {
            s.Registers[1] = operand;
        }

        if (status != uint.MaxValue)
        {
            s.Registers[6] = status;
        }

        s.EnableIrq = seed & 1;
        s.EnableFiq = (seed >> 1) & 1;
        s.FirMove = seed & 1;
        s.Fiq = seed == 2 ? 1u : 0u;
        s.Irq = seed == 1 ? 1u : 0u;
        s.PendingInterrupts = seed == 3 ? 0x102u : 0u;
        s.ShiftBuffer = seed + 1;
        s.IrqShiftBuffer = seed + 5;
        s.FiqShiftBuffer = seed + 9;
        s.Aq = seed & 1;
        s.Fraction = seed & 1;
        s.Bank = seed & 1;
        s.NestedInterrupts = seed == 3 ? 1u : 0u;
        s.Priority = 8;
        s.DivisionBit = uint.MaxValue;
        bus.Memory[cpu.ProgramCounter] = opcode;
        bus.Memory[(cpu.ProgramCounter + 1) & 0x3fffff] = immediate;
        bus.Memory[(cpu.ProgramCounter + 2) & 0x3fffff] = 0xbeef;
        uint failed = 0;
        uint cycles = 0;
        try
        {
            cycles = (uint)cpu.Step();
        }
        catch (NotSupportedException)
        {
            failed = 1;
        }

        uint[] actual =
        [
            failed,
            cycles,
            ..s.Registers,
            ..s.SecondaryBank,
            s.EnableIrq,
            s.EnableFiq,
            s.FirMove,
            s.Fiq,
            s.Irq,
            s.PendingInterrupts,
            s.ShiftBuffer,
            s.IrqShiftBuffer,
            s.FiqShiftBuffer,
            s.Aq,
            s.Fraction,
            s.Bank,
            s.NestedInterrupts,
            s.Priority,
            s.DivisionBit,
            s.DivisionDividend,
            s.DivisionDivisor,
            s.DivisionAccumulator,
            s.Argument0,
            s.Argument1,
            s.JumpDestination,
            (uint)s.CycleBudget,
            bus.Hash
        ];
        for (int field = 0; field < actual.Length; field++)
        {
            uint expected = reader.ReadUInt32();
            if (expected != actual[field])
            {
                throw new Exception(
                $"CPU divergence: seed={seed}, opcode={opcode:x4}, immediate={immediate:x4}, field={field}, C++={expected:x8}, C#={actual[field]:x8}.");
            }
        }
    }
}
