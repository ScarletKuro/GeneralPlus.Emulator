// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests.Cpu;

public sealed class CpuTests
{
    [Fact]
    public void ResetReadsTheResetVector()
    {
        var (cpu, _) = CreateProgram(0xee41);

        Assert.Equal(0x8000u, cpu.ProgramCounter);
    }

    [Fact]
    public void ImmediateLoadHasTwoCycles()
    {
        var (cpu, _) = CreateProgram(0x9309, 0x1234);

        int cycles = cpu.Step();

        Assert.Equal(2, cycles);
        Assert.Equal(0x1234u, cpu.State.Registers[1]);
        Assert.Equal(0x8002u, cpu.ProgramCounter);
    }

    [Fact]
    public void AdditionWrapsAndSetsCarryAndZero()
    {
        var (cpu, _) = CreateProgram(0x9309, 0xffff, 0x0241);
        cpu.Step();

        int cycles = cpu.Step();

        Assert.Equal(1, cycles);
        Assert.Equal(0u, cpu.State.Registers[1]);
        Assert.Equal(UnspCpu.Carry | UnspCpu.Zero, (int)cpu.State.Registers[6] & (UnspCpu.Carry | UnspCpu.Zero));
    }

    [Fact]
    public void TakenBranchSkipsTheNextLoad()
    {
        var (cpu, _) = CreateProgram(0x9309, 0xffff, 0x0241, 0x5e01, 0x9243, 0x9247);
        cpu.Step();
        cpu.Step();

        Assert.Equal(4, cpu.Step());
        Assert.Equal(0x8005u, cpu.ProgramCounter);
        cpu.Step();
        Assert.Equal(7u, cpu.State.Registers[1]);
    }

    [Fact]
    public void FarCallAndReturnRestoreProgramCounterAndStack()
    {
        var (cpu, memory) = CreateProgram(0xf040, 0x8100);
        memory[0x8100] = 0x9a90;
        cpu.State.Registers[0] = 0x200;

        Assert.Equal(3, cpu.Step());
        Assert.Equal(0x8100u, cpu.ProgramCounter);
        Assert.Equal(0x1feu, cpu.State.Registers[0]);
        cpu.Step();
        Assert.Equal(0x8002u, cpu.ProgramCounter);
        Assert.Equal(0x200u, cpu.State.Registers[0]);
    }

    [Theory]
    [InlineData(0x400000u, 0u)]
    [InlineData(0x400123u, 0x123u)]
    [InlineData(0x3fffffu, 0x3fffffu)]
    public void ProgramCounterUsesTwentyTwoBits(uint address, uint expected)
    {
        var (cpu, _) = CreateProgram(0xee41);

        cpu.SetProgramCounter(address);

        Assert.Equal(expected, cpu.ProgramCounter);
    }

    [Fact]
    public void UnsupportedInstructionReportsItsOpcode()
    {
        var (cpu, _) = CreateProgram(0xf162);

        var exception = Assert.Throws<NotSupportedException>(() => cpu.Step());

        Assert.Contains("f162", exception.Message);
    }

    [Fact]
    public void ArithmeticShiftRightOfANegativeValueKeepsSixteenBits()
    {
        var (cpu, _) = CreateProgram(0xe30a); // r1 = r1 asr r2
        cpu.State.Registers[1] = 0x8000;
        cpu.State.Registers[2] = 1;

        cpu.Step();

        Assert.Equal(0xc000u, cpu.State.Registers[1]);
    }

    [Fact]
    public void ArithmeticShiftIntoThePcLeavesTheCodeSegment()
    {
        var (cpu, _) = CreateProgram(0xef08); // pc = pc asr sp
        cpu.State.Registers[0] = 1;

        cpu.Step();

        // PC was 0x8001 during the instruction: 0x8001 asr 1 = 0xc000.
        Assert.Equal(0x00c000u, cpu.ProgramCounter);
        Assert.Equal(0u, cpu.State.Registers[6] & 0x3f);
    }

    [Fact]
    public void CodeAndDataSegmentsAreIndependent()
    {
        var (cpu, _) = CreateProgram(0xee41);
        cpu.SetProgramCounter(0x10000);
        cpu.DataSegment = 37;
        Assert.True(cpu.ProgramCounter == 0x10000 && cpu.DataSegment == 37, "Independent code/data segments.");
    }

    [Fact]
    public void ExtendedPushAndPopPreserveTheUpperRegisters()
    {
        var (cpu, _) = CreateProgram(0xff80, 0x8e20, 0xff80, 0x0e20);
        cpu.State.Registers[0] = 0x200;
        for (int i = 8; i < 16; i++)
        {
            cpu.State.Registers[i] = (uint)(0xa000 + i);
        }

        cpu.Step();
        Assert.True(cpu.State.Registers[0] == 0x1f8, "Extended push saves eight registers.");
        cpu.State.Registers[8..].Clear();
        cpu.Step();
        for (int i = 8; i < 16; i++)
        {
            Assert.True(cpu.State.Registers[i] == 0xa000 + i, "Extended pop restores register.");
        }
    }

    [Fact]
    public void InterruptsPreserveMultiwordShiftsAtEveryInstructionBoundary()
    {
        ushort[] shifts = [0x9341, 0xc954, 0x9582, 0xc954, 0x9783, 0xc954, 0x9984];
        for (int boundary = 0; boundary < shifts.Length; boundary++)
        {
            var (cpu, memory) = CreateProgram(shifts);
            cpu.State.Registers[0] = 0x200;
            cpu.State.Registers[1] = 0x8001;
            cpu.State.Registers[2] = 0x8002;
            cpu.State.Registers[3] = 0x8003;
            cpu.State.Registers[4] = 0;
            ushort[] handler = [0xdaa8, 0x9309, 0xffff, 0x9361, 0x90a8, 0x9a98];
            handler.CopyTo(memory, 0x8100);
            cpu.VectorBase = 0x100;
            memory[0x108] = 0x8100;
            cpu.State.EnableIrq = 1;
            for (int i = 0; i < shifts.Length; i++)
            {
                if (i == boundary)
                {
                    cpu.SetInterruptLine(UnspCpu.Irq0Line, true);
                }

                cpu.Step();
                if (i == boundary)
                {
                    cpu.SetInterruptLine(UnspCpu.Irq0Line, false);
                    for (int j = 0; j < 5; j++)
                    {
                        cpu.Step();
                    }
                }
            }
            Assert.True(cpu.State.Registers[1] == 2 && cpu.State.Registers[2] == 5 &&
                cpu.State.Registers[3] == 7 && cpu.State.Registers[4] == 1,
                $"Audio IRQ preserves the foreground multiword shift at boundary {boundary} (clock jump regression).");
        }
    }

    [Fact]
    public void FastAndNestedInterruptsKeepSeparateShiftBuffers()
    {
        var (cpu, memory) = CreateProgram(0xf165);
        cpu.State.Registers[0] = 0x200;
        cpu.VectorBase = 0x100;
        memory[0x106] = 0x8100;
        memory[0x8100] = 0x9a98;
        cpu.State.EnableFiq = 1;
        cpu.State.Irq = 1;
        cpu.State.ShiftBuffer = 3;
        cpu.State.IrqShiftBuffer = 5;
        cpu.SetInterruptLine(UnspCpu.FiqLine, true);
        cpu.Step();
        cpu.Flags = (ushort)((cpu.Flags & ~0x780) | 0x380);
        Assert.True(cpu.State.FiqShiftBuffer == 7 && cpu.State.IrqShiftBuffer == 5 && cpu.State.ShiftBuffer == 3, "FIQ preemption isolates all three shift buffers.");
        cpu.SetInterruptLine(UnspCpu.FiqLine, false);
        cpu.Step();
        Assert.True(((cpu.Flags >> 7) & 15) == 5, "FIQ return restores the IRQ context.");
        cpu.State.Irq = 0;
        cpu.State.NestedInterrupts = 1;
        cpu.State.EnableIrq = 1;
        cpu.State.Priority = 8;
        memory[0x108] = 0x8100;
        cpu.SetInterruptLine(UnspCpu.Irq0Line, true);
        cpu.Step();
        cpu.State.ShiftBuffer = 9;
        cpu.SetInterruptLine(UnspCpu.Irq0Line, false);
        cpu.Step();
        Assert.True(cpu.State.ShiftBuffer == 3, "Nested IRQ restores SB through stacked FR.");
    }

    /// <summary>
    /// [A16] = Rs # Rd: the register in bits 2-0 is the left operand. The Programmer's Guide (4.1.2) writes
    /// Rd # Rs, but compiled code subtracts from a variable in this way, holding the variable in bits 2-0.
    /// </summary>
    [Fact]
    public void ResultsWrittenToMemoryTakeTheLowRegisterFirst()
    {
        var (cpu, memory) = CreateProgram(
            0x9311, 0x0200, // r1 = [0200]
            0x9512, 0x0201, // r2 = [0201]
            0x2519, 0x0200); // [0200] = r1 - r2
        memory[0x200] = 10;
        memory[0x201] = 3;

        for (int count = 0; count < 3; count++)
        {
            cpu.Step();
        }

        Assert.Equal(7, memory[0x200]);
        Assert.Equal(UnspCpu.Carry, cpu.State.Registers[6] & UnspCpu.Carry);
        Assert.Equal(0x8006u, cpu.ProgramCounter);
    }

    /// <summary>
    /// [A16] = Rb # Ra in extended instructions as well: note v of the vendor's Instruction Set Summary
    /// makes the register in bits 3-0 the left operand, and the one stored.
    /// </summary>
    [Theory]
    [InlineData(0x2272, 0xfffa)] // [0200] = r2 - r1
    [InlineData(0x6272, 0xfff7)] // [0200] = -r1
    [InlineData(0x9272, 9)] // [0200] = r1, setting flags
    [InlineData(0xd272, 3)] // [0200] = r2
    public void ExtendedResultsWrittenToMemoryTakeTheLowRegisterFirst(int extension, int stored)
    {
        var (cpu, memory) = CreateProgram(0xff80, (ushort)extension, 0x0200);
        cpu.State.Registers[1] = 9;
        cpu.State.Registers[2] = 3;

        cpu.Step();

        Assert.Equal(stored, memory[0x200]);
        Assert.Equal(0x8003u, cpu.ProgramCounter);
    }

    /// <summary>A push of more registers than there are stays within the register file.</summary>
    [Fact]
    public void PushPastTheFirstRegisterWraps()
    {
        // push of seven registers from r1 down, to [sp]
        var (cpu, memory) = CreateProgram(0xd2b8);
        cpu.State.Registers[0] = 0x2000;
        cpu.State.Registers[1] = 0x1111;
        cpu.State.Registers[5] = 0x5555;

        cpu.Step();

        Assert.Equal(0x1111, memory[0x2000]);
        Assert.Equal(0x5555, memory[0x1ffc]);
        Assert.Equal(0x1ff9u, cpu.State.Registers[0]);
    }

    private static (UnspCpu Cpu, ushort[] Memory) CreateProgram(params ushort[] program)
    {
        var memory = new ushort[0x400000];
        memory[0x8fff] = 0x8000;
        program.CopyTo(memory, 0x8000);
        var cpu = new UnspCpu(new ArrayBus(memory), Gpl951xx.MemoryLayout);
        cpu.Reset();
        return (cpu, memory);
    }
}
