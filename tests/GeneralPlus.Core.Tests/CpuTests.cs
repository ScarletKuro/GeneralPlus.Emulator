// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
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
    public void ImmediateLoadHasFourCycles()
    {
        var (cpu, _) = CreateProgram(0x9309, 0x1234);

        int cycles = cpu.Step();

        Assert.Equal(4, cycles);
        Assert.Equal(0x1234u, cpu.State.Registers[1]);
        Assert.Equal(0x8002u, cpu.ProgramCounter);
    }

    [Fact]
    public void AdditionWrapsAndSetsCarryAndZero()
    {
        var (cpu, _) = CreateProgram(0x9309, 0xffff, 0x0241);
        cpu.Step();

        int cycles = cpu.Step();

        Assert.Equal(2, cycles);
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

        Assert.Equal(9, cpu.Step());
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

    private static (UnspCpu Cpu, ushort[] Memory) CreateProgram(params ushort[] program)
    {
        var memory = new ushort[0x400000];
        memory[0x8fff] = 0x8000;
        program.CopyTo(memory, 0x8000);
        var cpu = new UnspCpu(address => memory[address], (address, value) => memory[address] = value);
        cpu.Reset();
        return (cpu, memory);
    }
}
