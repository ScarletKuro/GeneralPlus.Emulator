// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951xx;
using Xunit;

namespace GeneralPlus.Core.Tests;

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
