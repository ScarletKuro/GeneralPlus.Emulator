// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class CpuTimingTests
{
    [Theory]
    [InlineData(0x9241, 0, 1)] // IM6
    [InlineData(0x9309, 0x1234, 2)] // IM16
    [InlineData(0x9302, 0, 1)] // register
    [InlineData(0x9203, 0, 2)] // BP-relative read
    [InlineData(0xd203, 0, 1)] // BP-relative store
    [InlineData(0x93c3, 0, 1)] // A6 read
    [InlineData(0x9313, 0x100, 2)] // A16 read
    [InlineData(0x92c2, 0, 2)] // indirect read
    [InlineData(0x92da, 0, 3)] // preincrement read
    [InlineData(0xf70c, 0, 1)] // register MUL
    [InlineData(0xe20a, 0, 1)] // unsigned MUL
    [InlineData(0xdaa8, 0, 6)] // PUSH five registers
    [InlineData(0x90a8, 0, 7)] // POP five registers
    [InlineData(0xf040, 0x8100, 3)] // CALL
    [InlineData(0xfe80, 0x8100, 3)] // GOTO
    [InlineData(0xf165, 0, 1)] // NOP
    [InlineData(0xe260, 0, 1)] // register bit operation
    public void InstructionsUseDocumentedCosts(int opcode, int operand, int expected)
    {
        var (cpu, _) = Program((ushort)opcode, (ushort)operand);
        Assert.Equal(expected, cpu.Step());
    }

    [Fact]
    public void UntakenAndTakenBranchesHaveDifferentCostsEvenForZeroDisplacement()
    {
        var (cpu, _) = Program(0x5e00, 0x5e00);
        Assert.Equal(1, cpu.Step());
        cpu.State.Registers[6] |= UnspCpu.Zero;
        Assert.Equal(4, cpu.Step());
    }

    [Fact]
    public void AddressDependencyAddsOneCycle()
    {
        var (cpu, memory) = Program(0x9509, 0x100, 0x92c2);
        memory[0x100] = 0x1234;
        Assert.Equal(2, cpu.Step());
        Assert.Equal(3, cpu.Step());
        Assert.Equal(0x1234u, cpu.State.Registers[1]);
    }

    [Fact]
    public void StoreThenReadStallsWithoutRepeatingTheBusAccess()
    {
        var (cpu, _) = Program(0xd3c3, 0x95c4);
        int reads = 0;
        int writes = 0;
        cpu.MemoryWaitCycles = (_, access) =>
        {
            reads += access == CpuMemoryAccess.Read ? 1 : 0;
            writes += access == CpuMemoryAccess.Write ? 1 : 0;
            return 0;
        };
        Assert.Equal(1, cpu.Step());
        Assert.Equal(2, cpu.Step());
        Assert.Equal(1, reads);
        Assert.Equal(1, writes);
    }

    [Fact]
    public void ShiftAndBankDependenciesStall()
    {
        var (shift, _) = Program(0x9509, 1, 0x935a);
        shift.Step();
        Assert.Equal(2, shift.Step());

        var (bank, _) = Program(0xf14b, 0x9302);
        bank.Step();
        Assert.Equal(2, bank.Step());
    }

    [Fact]
    public void MultiplyResultHasTheDocumentedForwardingStallAfterAnInterveningInstruction()
    {
        var (cpu, _) = Program(0xf70c, 0xf165, 0x2504);
        cpu.Step();
        cpu.Step();
        Assert.Equal(2, cpu.Step());
    }

    [Fact]
    public void MultiplyResultReadImmediatelyStallsTwoCycles()
    {
        var (cpu, _) = Program(0xf70c, 0x2504); // MUL; R2 -= R4
        cpu.Step();
        Assert.Equal(3, cpu.Step());
    }

    [Fact]
    public void OverwritingMultiplyResultsDoesNotCreateAFalseReadDependency()
    {
        var (cpu, _) = Program(0xf70c, 0x0709, 10); // MUL; R3 = R1 + IM16
        cpu.State.Registers[1] = 5;
        Assert.Equal(1, cpu.Step());
        Assert.Equal(2, cpu.Step());
        Assert.Equal(15u, cpu.State.Registers[3]);
    }

    [Fact]
    public void ExtendedInstructionsIncludeTheirExtraWords()
    {
        var (cpu, _) = Program(0xff80, 0x9041, 0x1234, 0xff80, 0x9241, 0x5678);
        Assert.Equal(3, cpu.Step());
        Assert.Equal(3, cpu.Step());
        Assert.Equal(0x8006u, cpu.ProgramCounter);
    }

    [Theory]
    [InlineData(false, false, 4)]
    [InlineData(false, true, 5)]
    [InlineData(true, false, 6)]
    [InlineData(true, true, 6)]
    public void MulsCostsDependOnMemoryBusContentionAndFirMovement(bool conflict, bool move, int expected)
    {
        var (cpu, memory) = Program(0xf191); // MULS [SP], [R1], 2
        cpu.State.Registers[1] = 0x300;
        memory[0x200] = 2;
        memory[0x201] = 3;
        memory[0x300] = 5;
        memory[0x301] = 7;
        cpu.State.FirMove = move ? 1u : 0u;
        cpu.MemoryRegion = address => conflict ? 0 : address < 0x300 ? 0 : 1;
        Assert.Equal(expected, cpu.Step());
        Assert.Equal(31u, cpu.State.Registers[3]);
    }

    [Fact]
    public void MemoryWaitsFollowControlFlowFormulas()
    {
        var (cpu, _) = Program(0xf040, 0x8100);
        cpu.MemoryWaitCycles = (_, access) => access == CpuMemoryAccess.Instruction ? 2 : 3;
        Assert.Equal(3 + (2 * 2) + (2 * 3), cpu.Step());

        var (branch, _) = Program(0xee00);
        branch.MemoryWaitCycles = (_, _) => 2;
        Assert.Equal(4 + (2 * 2), branch.Step());
    }

    [Theory]
    [InlineData(false, 5)]
    [InlineData(true, 6)]
    public void InterruptEntryCostsAreIncludedAndMaskedFiqDoesNotBlockIrq(bool nested, int expected)
    {
        var (cpu, memory) = Program(0xf165);
        cpu.VectorBase = 0xfff0;
        memory[0xfff8] = 0x8100;
        cpu.State.EnableIrq = 1;
        cpu.State.NestedInterrupts = nested ? 1u : 0u;
        cpu.SetInterruptLine(UnspCpu.FiqLine, true);
        cpu.SetInterruptLine(UnspCpu.Irq0Line, true);
        Assert.Equal(expected, cpu.Step());
        Assert.Equal(0x8100u, cpu.ProgramCounter);
        Assert.Equal(1u, cpu.State.Irq);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FiqReturnPopsOnlyWhatFiqEntryPushedEvenWithNesting(bool nested)
    {
        // FIQ entry pushes PC and SR; only IRQ entry with nesting also pushes FR.
        var (cpu, memory) = Program(0xf165, 0xf165);
        cpu.VectorBase = 0xfff0;
        memory[0xfff6] = 0x8100;
        memory[0x8100] = 0x9a98; // reti
        cpu.State.EnableFiq = 1;
        cpu.State.EnableIrq = 1;
        cpu.State.NestedInterrupts = nested ? 1u : 0u;
        cpu.SetInterruptLine(UnspCpu.FiqLine, true);
        cpu.Step();
        Assert.Equal(0x8100u, cpu.ProgramCounter);
        ushort returnAddress = memory[0x200];
        cpu.SetInterruptLine(UnspCpu.FiqLine, false);

        cpu.Step();

        Assert.Equal(returnAddress, (ushort)cpu.ProgramCounter);
        Assert.Equal(0x200u, cpu.State.Registers[0]);
        Assert.Equal(0u, cpu.State.Fiq);
        Assert.Equal(nested ? 1u : 0u, cpu.State.NestedInterrupts);
    }

    private static (UnspCpu Cpu, ushort[] Memory) Program(params ushort[] words)
    {
        var memory = new ushort[0x10000];
        words.CopyTo(memory, 0x8000);
        memory[0x8fff] = 0x8000;
        var cpu = new UnspCpu(new ArrayBus(memory), Gpl951xx.MemoryLayout);
        cpu.Reset();
        cpu.State.Registers[0] = 0x200;
        cpu.State.Registers[2] = 0x100;
        cpu.State.Registers[5] = 0x100;
        return (cpu, memory);
    }
}
