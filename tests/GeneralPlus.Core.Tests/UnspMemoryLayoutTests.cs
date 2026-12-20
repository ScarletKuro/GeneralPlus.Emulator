// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class UnspMemoryLayoutTests
{
    [Theory]
    [InlineData(0u, 0x8000u, 0x9000u, 0x9000u, 0x200000u, 0x8fffu)]
    [InlineData(0x9000u, 0x8000u, 0x9000u, 0x9000u, 0x200000u, 0x8fffu)]
    [InlineData(0x7000u, 0x9000u, 0x8000u, 0x9000u, 0x200000u, 0x8fffu)]
    [InlineData(0x7000u, 0x8000u, 0xa000u, 0x9000u, 0x200000u, 0x8fffu)]
    [InlineData(0x7000u, 0x8000u, 0x9000u, 0x9000u, 0x400001u, 0x8fffu)]
    [InlineData(0x7000u, 0x8000u, 0x9000u, 0x9000u, 0x200000u, 0x400000u)]
    [InlineData(0x7100u, 0x8000u, 0x9000u, 0x9000u, 0x200000u, 0x8fffu)]
    [InlineData(0x7000u, 0x10000u, 0x10400u, 0x10400u, 0x200000u, 0x8fffu)]
    public void RegionsOutOfOrderOrRangeAreRejected(uint ramEnd, uint bootRomStart, uint bootRomEnd, uint flashStart, uint flashEnd,
        uint resetVector)
    {
        var layout = new UnspMemoryLayout(ramEnd, bootRomStart, bootRomEnd, flashStart, flashEnd, resetVector);

        Assert.Throws<ArgumentException>(() => new UnspCpu(new ArrayBus(new ushort[0x10000]), layout));
    }

    [Fact]
    public void Gpl951xxLayoutIsValid()
    {
        Gpl951xx.MemoryLayout.Validate();
    }

    [Fact]
    public void ResetLoadsTheProgramCounterFromTheLayoutsResetVector()
    {
        var memory = new ushort[0x10000];
        memory[0x8fff] = 0x8000;
        memory[0x8ff7] = 0x9123;
        var cpu = new UnspCpu(new ArrayBus(memory), Gpl951xx.MemoryLayout with { ResetVector = 0x8ff7 });

        cpu.Reset();

        Assert.Equal(0x9123u, cpu.ProgramCounter);
    }

    [Fact]
    public void MissingFlashUsesTheBusEvenWithDirectBootRomReads()
    {
        var layout = new UnspMemoryLayout(0x4000, 0x6000, 0x6800, 0xa000, 0xc000, 0x67ff);
        var memory = new ushort[0x10000];
        memory[layout.ResetVector] = 0x6000;
        memory[0x6000] = 0x9311; // r1 = [0xa000]
        memory[0x6001] = 0xa000;
        memory[0xa000] = 0x1234;
        var cpu = new UnspCpu(new ArrayBus(memory), layout);
        cpu.MapDirectMemory(memory, []);
        cpu.Reset();

        cpu.Step();

        Assert.Equal(0x1234u, cpu.State.Registers[1]);
        Assert.Equal(0x6002u, cpu.ProgramCounter);
    }

    [Theory]
    [InlineData(0x7000u, false)]
    [InlineData(0x2800u, true)]
    public void StoresBypassTheBusOnlyBelowTheLayoutsRamEnd(uint ramEnd, bool throughBus)
    {
        var memory = new ushort[0x10000];
        memory[0x8fff] = 0x8000; // reset vector
        memory[0x8000] = 0x9241; // r1 = 1
        memory[0x8001] = 0xd319; // [0x3000] = r1 (two words)
        memory[0x8002] = 0x3000;
        var bus = new WriteRecordingBus(memory);
        var layout = Gpl951xx.MemoryLayout with { RamEnd = ramEnd };
        var cpu = new UnspCpu(bus, layout);
        cpu.MapDirectMemory(memory, []);
        cpu.Reset();

        cpu.Step();
        cpu.Step();

        Assert.Equal(1, memory[0x3000]);
        Assert.Equal(throughBus, bus.Writes.Contains(0x3000u));
    }
}
