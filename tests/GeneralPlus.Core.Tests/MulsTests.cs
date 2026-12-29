// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests;

/// <summary>
/// MULS (sum of products of [rd + i] and [rs + i]) against values worked out by
/// hand: engines agreeing with each other cannot check the interpreter they share.
/// </summary>
public sealed class MulsTests
{
    // MULS [r1], [r2], 1 as ss (0xf38a) and us (0xf28a): [rs] is signed in both;
    // [rd] is signed in ss and unsigned in us.
    [Theory]
    [InlineData(0xf38a, 0x8000, 0xffff, 0x00008000u)]
    [InlineData(0xf28a, 0x8000, 0xffff, 0xffff8000u)]
    [InlineData(0xf38a, 0x8000, 0x0002, 0xffff0000u)]
    [InlineData(0xf28a, 0x8000, 0x0002, 0x00010000u)]
    public void SignModeDecidesWhetherTheRdOperandIsSigned(int op, int left, int right, uint product)
    {
        (UnspCpu cpu, ushort[] memory) = CreateProgram((ushort)op);
        cpu.State.Registers[1] = 0x0100;
        cpu.State.Registers[2] = 0x0200;
        memory[0x0100] = (ushort)left;
        memory[0x0200] = (ushort)right;

        cpu.Step();

        Assert.Equal(product, (cpu.State.Registers[4] << 16) | cpu.State.Registers[3]);
        Assert.Equal(0x0101u, cpu.State.Registers[1]);
        Assert.Equal(0x0201u, cpu.State.Registers[2]);
    }

    [Fact]
    public void UnsignedFormWithTheUpperSizeBitSumsEightTerms()
    {
        // MULS [r1], [r2], us, 8 (0xf2c2): 8 * 65535 * 1.
        (UnspCpu cpu, ushort[] memory) = CreateProgram(0xf2c2);
        cpu.State.Registers[1] = 0x0100;
        cpu.State.Registers[2] = 0x0200;
        for (int i = 0; i < 8; i++)
        {
            memory[0x0100 + i] = 0xffff;
            memory[0x0200 + i] = 1;
        }

        cpu.Step();

        Assert.Equal(0x7fff8u, (cpu.State.Registers[4] << 16) | cpu.State.Registers[3]);
        Assert.Equal(0x0108u, cpu.State.Registers[1]);
        Assert.Equal(0x0208u, cpu.State.Registers[2]);
    }

    [Fact]
    public void AliasedPointersAdvanceTwice()
    {
        // MULS [r1], [r1], 2: 2 * 2 + 3 * 3; r1 advances as rd, then as rs.
        (UnspCpu cpu, ushort[] memory) = CreateProgram(0xf391);
        cpu.State.Registers[1] = 0x0100;
        memory[0x0100] = 2;
        memory[0x0101] = 3;

        cpu.Step();

        Assert.Equal(0x0104u, cpu.State.Registers[1]);
        Assert.Equal(13u, cpu.State.Registers[3]);
        Assert.Equal(0u, cpu.State.Registers[4]);
    }

    [Fact]
    public void PointerAtTheTopWrapsToZero()
    {
        // MULS [r1], [r2], 1: 5 * 7.
        (UnspCpu cpu, ushort[] memory) = CreateProgram(0xf38a);
        cpu.State.Registers[1] = 0xffff;
        cpu.State.Registers[2] = 0x0200;
        memory[0xffff] = 5;
        memory[0x0200] = 7;

        cpu.Step();

        Assert.Equal(0x0000u, cpu.State.Registers[1]);
        Assert.Equal(0x0201u, cpu.State.Registers[2]);
        Assert.Equal(35u, cpu.State.Registers[3]);
    }

    [Fact]
    public void OperandsAcrossTheTopWrapToTheFirstWord()
    {
        // MULS [r1], [r2], 3 from 0xfffe reads 0xfffe, 0xffff and 0x0000, not 0x10000.
        (UnspCpu cpu, ushort[] memory) = CreateProgram(0xf39a);
        cpu.State.Registers[1] = 0xfffe;
        cpu.State.Registers[2] = 0x0200;
        memory[0xfffe] = 1;
        memory[0xffff] = 2;
        memory[0x0000] = 3;
        memory[0x10000] = 100;
        memory[0x0200] = 1;
        memory[0x0201] = 1;
        memory[0x0202] = 1;

        cpu.Step();

        Assert.Equal(6u, cpu.State.Registers[3]);
        Assert.Equal(0x0001u, cpu.State.Registers[1]);
    }

    [Fact]
    public void FirMoveShiftsOperandsWithinTheFirstWords()
    {
        // With FIR move, [rd + i] takes [rd + i - 1]: from 0xfffe, 0xffff and 0x0000 are written.
        (UnspCpu cpu, ushort[] memory) = CreateProgram(0xf39a);
        cpu.State.FirMove = 1;
        cpu.State.Registers[1] = 0xfffe;
        cpu.State.Registers[2] = 0x0200;
        memory[0xfffe] = 1;
        memory[0xffff] = 2;
        memory[0x0000] = 3;

        cpu.Step();

        Assert.Equal(1, memory[0xfffe]);
        Assert.Equal(1, memory[0xffff]);
        Assert.Equal(2, memory[0x0000]);
        Assert.Equal(0, memory[0x10000]);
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
