// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class MemoryBusTests
{
    [Fact]
    public void WriterReplacingAQueuedWriterRunsForCompiledWritesToo()
    {
        var machine = SyntheticMachine.Create();
        Assert.Equal(CompiledRegisterAccess.QueuedWrite, machine.Bus.CompiledAccess(0x7050) & CompiledRegisterAccess.QueuedWrite);
        int calls = 0;

        machine.Bus.Registers.MapWrite(0x7050, (_, _, _) => calls++);
        machine.Bus.Write(0x7050, 1);

        Assert.Equal(1, calls);
        Assert.Equal(CompiledRegisterAccess.None, machine.Bus.CompiledAccess(0x7050) & CompiledRegisterAccess.QueuedWrite);
        Assert.Equal(0u, machine.Bus.QueuedWriteCapture(0x7050));
    }

    [Fact]
    public void BootRomIsLittleEndianAndReadOnly()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        boot[0] = 0x34;
        boot[1] = 0x12;
        var bus = new MemoryBus(boot);

        bus.Write(0x8000, 0xabcd);

        Assert.Equal((ushort)0x1234, bus.Read(0x8000));
    }

    [Fact]
    public void RamAddressesWrapAtTwentyTwoBits()
    {
        var bus = new MemoryBus();

        bus.Write(0x400123, 0x5678);

        Assert.Equal((ushort)0x5678, bus.Read(0x123));
    }

    [Fact]
    public void PaletteBanksRetainIndependentContents()
    {
        var bus = new MemoryBus();
        bus.Write(0x7301, 0x7c00);
        bus.Write(0x703a, 4);
        bus.Write(0x7301, 0x03e0);

        Assert.Equal((ushort)0x03e0, bus.Read(0x7301));
        bus.Write(0x703a, 0);
        Assert.Equal((ushort)0x7c00, bus.Read(0x7301));
    }

    [Fact]
    public void ResetClearsRamAndPreservesBootRom()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        boot[0] = 0x42;
        var bus = new MemoryBus(boot);
        bus.Write(0x123, 0xabcd);
        bus.Write(0x7300, 0x7fff);

        bus.Reset();

        Assert.Equal((ushort)0, bus.Read(0x123));
        Assert.Equal((ushort)0x42, bus.Read(0x8000));
        Assert.All(bus.Palette, value => Assert.Equal((ushort)0, value));
    }

    [Fact]
    public void UnconnectedPeripheralWriteFailsWithoutChangingMemory()
    {
        var bus = new MemoryBus();

        Assert.Throws<NotSupportedException>(() => bus.Write(0x79f4, 9));
        Assert.Equal((ushort)0, bus.Memory[0x79f4]);
    }

    [Fact]
    public void PeripheralWriteCallbackReceivesOldAndNewValues()
    {
        var bus = new MemoryBus();
        (uint Address, ushort Old, ushort New)? observed = null;
        bus.Registers.Declare(0x79f4, 0x79f4, RegisterTiming.None);
        bus.Registers.MapWrite(0x79f4, (address, oldValue, newValue) => observed = (address, oldValue, newValue));

        bus.Write(0x79f4, 9);

        Assert.Equal((0x79f4u, (ushort)0, (ushort)9), observed);
        Assert.Equal((ushort)9, bus.Memory[0x79f4]);
    }

    [Fact]
    public void MissingFlashReadsAsAllOnes()
    {
        var bus = new MemoryBus();

        Assert.Equal(ushort.MaxValue, bus.Read(0x9000));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(8191)]
    [InlineData(8193)]
    public void IncorrectBootRomLengthIsRejected(int length)
    {
        Assert.Throws<ArgumentException>(() => new MemoryBus(new byte[length]));
    }
}
