// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// Randomized comparison of block execution against instruction-by-instruction
/// execution: random code, registers, cycle budgets, interrupt lines and
/// register accesses must give identical machine-visible results.
/// </summary>
public sealed class BlockDifferentialTests
{
    private const int MemoryWords = 0x400000;
    private const uint CodeStart = 0x8000;
    private const uint CodeEnd = 0x8fe0;

    [Theory]
    [MemberData(nameof(Seeds))]
    public void BlocksMatchInstructionByInstructionExecution(int seed)
    {
        ushort[] code = CreateMemory(seed);
        var blockRun = new Run(code, seed);
        var reference = new Run(code, seed);

        blockRun.Execute(singleStep: false);
        reference.Execute(singleStep: true);

        int mismatch = FirstMismatch(reference.Log, blockRun.Log);
        Assert.True(mismatch < 0, mismatch < 0 ? "" : $"Seed {seed}: event {mismatch} differs: expected [{Entry(reference.Log, mismatch - 1)}] then [{Entry(reference.Log, mismatch)}], blocks gave [{Entry(blockRun.Log, mismatch)}].");
        Assert.Equal(reference.Cpu.InstructionCount, blockRun.Cpu.InstructionCount);
        Assert.Equal(reference.Cpu.PendingCycles, blockRun.Cpu.PendingCycles);
        // An unsupported opcode is a fatal emulation error: both runs logged
        // where it stopped them, and the registers after it mean nothing (a
        // block keeps its program counter in a local).
        if (!reference.Faulted)
        {
            bool stateMatches = reference.Cpu.State.Matches(blockRun.Cpu.State);
            Assert.True(stateMatches, stateMatches ? "" : $"Seed {seed}: CPU state differs: {Difference(reference.Cpu.State, blockRun.Cpu.State)}");
            Assert.Equal(reference.Cpu.ProgramCounter, blockRun.Cpu.ProgramCounter);
        }
        Assert.True(reference.Memory.AsSpan().SequenceEqual(blockRun.Memory), $"Seed {seed}: memory differs.");
    }

    /// <summary>
    /// A followed call flushes the pipeline, so a multiplier result read just
    /// after it, two instructions after the multiply, does not stall. Random
    /// code rarely builds that sequence; this code repeats it.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void FollowedCallsEmptyThePipeline(int seed)
    {
        ushort[] code = CreateMemory(seed);
        for (uint address = CodeStart; address + 4 <= CodeEnd; address += 4)
        {
            code[address] = 0xf20a; // mul r1, r2: results in R3 and R4
            code[address + 1] = 0xf040; // call to the next instruction
            code[address + 2] = (ushort)(address + 3);
            code[address + 3] = 0x9303; // r1 = r3
        }
        var blockRun = new Run(code, seed);
        var reference = new Run(code, seed);

        blockRun.Execute(singleStep: false);
        reference.Execute(singleStep: true);

        int mismatch = FirstMismatch(reference.Log, blockRun.Log);
        Assert.True(mismatch < 0, mismatch < 0 ? "" : $"Seed {seed}: event {mismatch} differs: expected [{Entry(reference.Log, mismatch)}], blocks gave [{Entry(blockRun.Log, mismatch)}].");
        Assert.Equal(reference.Cpu.PendingCycles, blockRun.Cpu.PendingCycles);
        Assert.Equal(reference.Cpu.InstructionCount, blockRun.Cpu.InstructionCount);
    }

    private static int FirstMismatch(List<string> expected, List<string> actual)
    {
        for (int index = 0; index < Math.Max(expected.Count, actual.Count); index++)
        {
            if (index >= expected.Count || index >= actual.Count || expected[index] != actual[index])
            {
                return index;
            }
        }
        return -1;
    }

    private static string Entry(List<string> log, int index)
    {
        return index >= 0 && index < log.Count ? log[index] : "(none)";
    }

    /// <summary>The first differing state field, as reference vs block value.</summary>
    private static string Difference(in CpuState reference, in CpuState blocks)
    {
        for (int register = 0; register < CpuRegisters.Length; register++)
        {
            if (reference.Registers[register] != blocks.Registers[register])
            {
                return $"R{register} {reference.Registers[register]:x} vs {blocks.Registers[register]:x}";
            }
        }
        for (int register = 0; register < CpuRegisterBank.Length; register++)
        {
            if (reference.SecondaryBank[register] != blocks.SecondaryBank[register])
            {
                return $"secondary R{register + 1} {reference.SecondaryBank[register]:x} vs {blocks.SecondaryBank[register]:x}";
            }
        }
        // The register files are inline arrays, compared above: reflection cannot compare them.
        foreach (System.Reflection.FieldInfo field in typeof(CpuState).GetFields().Where(field => field.FieldType.IsPrimitive))
        {
            object? expected = field.GetValue(reference);
            object? actual = field.GetValue(blocks);
            if (!Equals(expected, actual))
            {
                return $"{field.Name} {expected:x} vs {actual:x}";
            }
        }
        return "none";
    }

    public static TheoryData<int> Seeds()
    {
        var seeds = new TheoryData<int>();
        for (int seed = 1; seed <= 64; seed++)
        {
            seeds.Add(seed);
        }
        return seeds;
    }

    /// <summary>
    /// Boot ROM words: mostly instructions blocks can hold, with FR writes
    /// (bank and interrupt changes, which end blocks) mixed in, calls and
    /// gotos into the code, which blocks follow, returns, which blocks
    /// predict, reti, extended pushes and pops of R8-R15, extended ALU
    /// operations with a 16-bit immediate, and interrupt
    /// vectors pointing back into the code.
    /// </summary>
    private static ushort[] CreateMemory(int seed)
    {
        var random = new Random(seed);
        var blockOpcodes = new List<ushort>();
        for (int opcode = 0; opcode < 0x10000; opcode++)
        {
            if (UnspCpu.TryGetBlockAccess((ushort)opcode, out _))
            {
                blockOpcodes.Add((ushort)opcode);
            }
        }
        var memory = new ushort[MemoryWords];
        for (uint address = CodeStart; address < CodeEnd; address++)
        {
            int choice = random.Next(100);
            if (choice == 10)
            {
                // Extended Ra = Rb op imm16: an operation, Ra and Rb in R0-R15 (SR and PC
                // sometimes, which blocks leave out), then the immediate.
                memory[address] = 0xff80;
                int ra = random.Next(16);
                memory[++address] = (ushort)((random.Next(13) << 12) | ((ra & 7) << 9) | ((ra >> 3) << 8) | 0x40 | random.Next(16));
                memory[++address] = (ushort)random.Next(0x10000);
                continue;
            }
            if (choice == 9)
            {
                // Extended push (bit 15) or pop of R8-R15: count, last register and
                // a stack pointer mostly in R0-R5, which blocks hold, sometimes not.
                memory[address] = 0xff80;
                int pointer = random.Next(8) < 7 ? random.Next(6) : random.Next(16);
                memory[++address] = (ushort)((random.Next(2) << 15) | (random.Next(8) << 12) | (random.Next(8) << 9) | 0x20 | pointer);
                continue;
            }
            if (choice is >= 4 and < 7)
            {
                // call (2%) or goto (1%) into the code: the second word is the target.
                memory[address] = choice < 6 ? (ushort)0xf040 : (ushort)0xfe80;
                memory[++address] = (ushort)(CodeStart + random.Next((int)(CodeEnd - CodeStart)));
                continue;
            }
            memory[address] = choice switch
            {
                < 3 => (ushort)(0xf038 | random.Next(6)), // fr = r0-r5
                // reti: interrupt sampling waits one instruction after it.
                < 4 => 0x9a98,
                // retf: a predicted return when it matches a followed call.
                < 9 => 0x9a90,
                // Every word is executable: jumps and vectors may land on what
                // another instruction uses as its operand.
                _ => blockOpcodes[random.Next(blockOpcodes.Count)]
            };
        }
        // RAM words double as return addresses and SR values for reti: code
        // addresses with clear code-segment bits.
        for (uint address = 0; address < 0x7000; address++)
        {
            memory[address] = (ushort)(CodeStart + (random.Next(0x3f) << 6));
        }
        for (uint vector = 0xfff0; vector <= 0xffff; vector++)
        {
            memory[vector] = (ushort)(CodeStart + random.Next(0x400));
        }
        return memory;
    }

    private sealed class Run : CpuBus, ICpuHost
    {
        private const int Callbacks = 400;
        private readonly Random _random;
        private int _remaining = Callbacks;

        public Run(ushort[] code, int seed)
        {
            Memory = (ushort[])code.Clone();
            _random = new Random(seed * 7919);
            Cpu = new UnspCpu(this);
            Cpu.MapDirectMemory(Memory, []);
            Cpu.Reset();
            // Hostile states: registers above 16 bits, as MULS leaves its
            // pointers, or at 0xffff, where a pre-increment steps DS; SR with
            // random flags and data segment.
            for (int register = 0; register < 6; register++)
            {
                Cpu.State.Registers[register] = RegisterValue();
            }
            for (int register = 8; register < 16; register++)
            {
                Cpu.State.Registers[register] = RegisterValue();
            }
            Cpu.State.Registers[6] = (uint)(_random.Next(0x10000) & ~0x3f);
            Cpu.SetProgramCounter(CodeStart + (uint)_random.Next(0x100));
            Cpu.EventCycleBudget = _random.Next(1, 64);
        }

        public UnspCpu Cpu { get; }

        public ushort[] Memory { get; }

        private uint RegisterValue()
        {
            // Above 16 bits as MULS leaves them, or 0xffff, where a pre-increment carries into DS.
            return _random.Next(8) switch
            {
                0 or 1 => 0x10000u + (uint)_random.Next(16),
                2 => 0xffff,
                _ => (uint)_random.Next(0x10000)
            };
        }

        // The registers as stored, PC aside: blocks keep the program counter
        // out of the register file, but every other value, its width and SR's
        // upper bits included, must match stepping where the bus can see it.
        private string StoredRegisters()
        {
            return string.Join(",", Enumerable.Range(0, 16).Where(register => register != 7)
                .Select(register => Cpu.State.Registers[register].ToString("x")));
        }

        public List<string> Log { get; } = [];

        public bool Stopped { get; private set; }

        public bool Faulted { get; private set; }

        public void Execute(bool singleStep)
        {
            Cpu.BeginExecution();
            try
            {
                while (!Stopped)
                {
                    Cpu.Run(this, observeLoops: false, singleStep ? 1 : int.MaxValue);
                }
            }
            catch (NotSupportedException exception)
            {
                // Random code may reach an unimplemented opcode; both runs must
                // reach it at the same point.
                Log.Add($"unsupported {Cpu.InstructionCount}: {exception.Message}");
                Faulted = true;
            }
            Cpu.EndExecution();
        }

        public override ushort Read(uint address)
        {
            return Memory[address & 0x3fffff];
        }

        public override void Write(uint address, ushort value)
        {
            address &= 0x3fffff;
            if (address >= 0x8000)
            {
                // As the machine bus: the boot ROM and flash are not CPU-writable.
                return;
            }
            Memory[address] = value;
            if (address is >= 0x7000 and < 0x8000)
            {
                // Like a register write that reschedules the next edge and
                // changes an interrupt source.
                Cpu.EventCycleBudget = Cpu.PendingCycles + _random.Next(1, 40);
                Log.Add($"write {address:x4} {Cpu.PendingCycles} {Cpu.EventCycleBudget} {StoredRegisters()}");
                Cpu.SetInterruptLine(_random.Next(1, 9), _random.Next(4) == 0);
            }
        }

        void ICpuHost.OnCycleBudgetReached()
        {
            Log.Add($"edge {Cpu.InstructionCount} {Cpu.PendingCycles} {Cpu.ProgramCounter:x6} {RegisterHash()}");
            // As the scheduler: pending cycles become machine time, then the
            // next edge sets a new budget and may change interrupt lines.
            Cpu.PendingCycles = 0;
            Cpu.EventCycleBudget = _random.Next(1, 120);
            if (_random.Next(3) == 0)
            {
                Cpu.SetInterruptLine(_random.Next(0, 9), _random.Next(2) == 0);
            }
            if (--_remaining == 0)
            {
                Stopped = true;
                Cpu.StopRequested = true;
            }
        }

        private string RegisterHash()
        {
            Cpu.WriteProgramCounterRegisters();
            return string.Join(",", Cpu.State.Registers[..].ToArray().Select(value => value.ToString("x")));
        }

        void ICpuHost.OnClockChanged()
        {
            Log.Add("clock");
        }

        void ICpuHost.OnInterruptEntered(int entryCycles)
        {
            Log.Add($"interrupt {Cpu.InstructionCount} {entryCycles}");
        }

        void ICpuHost.ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        {
        }

        void ICpuHost.OnEmptyBootRegion(uint address)
        {
        }
    }
}
