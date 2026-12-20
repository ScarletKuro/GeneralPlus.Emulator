// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class HardwareTests
{
    [Fact]
    public void MemoryMappingAndResetRespectRomAndVideoBanks()
    {
        var boot = new byte[MemoryBus.BootRomSize];
        boot[0] = 0x34;
        boot[1] = 0x12;
        boot[^2] = 0;
        boot[^1] = 0x80;
        var source = new byte[SpiFlash.Capacity];
        Array.Fill(source, (byte)255);
        source[0] = 0x47;
        source[1] = 0x50;
        source[0x3ee000] = 0x12;
        source[0x3ee001] = 0x34;
        source[0x7fe000] = 0x53;
        source[0x7fe001] = 0x43;
        var bus = new MemoryBus(boot, source);
        Assert.True(bus.Read(0x8000) == 0x1234, "Boot ROM is little-endian.");
        bus.Write(0x8000, 0xdead);
        Assert.True(bus.Read(0x8000) == 0x1234, "Boot ROM writes are ignored.");
        bus.Write(0x400123, 0x5678);
        Assert.True(bus.Read(0x123) == 0x5678, "RAM addresses wrap at 22 bits.");
        Assert.True(bus.Read(0x9000) == 0x5047, "XIP uses little-endian flash words.");
        Assert.True(bus.Read(0x200000) == 0x3412, "Bank zero aliases the first XIP bank.");
        bus.Write(0x7810, 1);
        Assert.True(bus.Read(0x200000) == 0x3412, "Bank one selects the first XIP bank.");
        bus.Write(0x7810, 2);
        Assert.True(bus.Read(0x208000) == 0x4353, "Bank two exposes firmware save sectors.");
        bus.Write(0x9000, 0);
        Assert.True(bus.Read(0x9000) == 0x5047, "XIP writes are ignored.");

        bus.Write(0x7301, 0x7c00);
        bus.Write(0x703a, 4);
        bus.Write(0x7301, 0x03e0);
        Assert.True(bus.Read(0x7301) == 0x03e0, "Palette window selects bank one.");
        bus.Write(0x703a, 0);
        Assert.True(bus.Read(0x7301) == 0x7c00, "Palette banks retain their contents.");
        bus.Write(0x707e, 3);
        bus.Write(0x7401, 0xabcd);
        Assert.True(bus.Sprites[3073] == 0xabcd, "Sprite bank selects a 1024-word window.");
        bus.Write(0x7070, 0x123);
        bus.Write(0x7071, 1023);
        bus.Write(0x7072, 1);
        Assert.True(bus.Sprites[4095] == 0x5678 && bus.Sprites[1023] == 0 && bus.Read(0x7072) == 0,
            "Sprite copy honors the selected bank, clips at its end and clears its length register.");

        Assert.ThrowsAny<NotSupportedException>(() => bus.Read(0x79f4));
        Assert.ThrowsAny<NotSupportedException>(() => bus.Write(0x79f4, 9));
        Assert.True(bus.Memory[0x79f4] == 0, "Rejected peripheral writes do not change backing memory.");
        bus.Registers.Declare(0x79f4, 0x79f4, RegisterTiming.None);
        bus.Registers.MapRead(0x79f4, address => (ushort)(address ^ 0x55));
        Assert.True(bus.Read(0x79f4) == (0x79f4 ^ 0x55), "Unported reads can be connected to the SoC.");
        bool callbackMatched = false;
        bus.Registers.MapWrite(0x79f4, (address, old, value) =>
        {
            callbackMatched = address == 0x79f4 && old == 0 && value == 9 && bus.Memory[address] == 9;
        });
        bus.Write(0x79f4, 9);
        Assert.True(callbackMatched, "SoC write callback receives old/new values after the backing write.");

        var cpu = new UnspCpu(bus, Gpl951xx.MemoryLayout);
        cpu.Reset();
        Assert.True(cpu.ProgramCounter == 0x8000, "CPU reset fetches its vector through the bus.");
        bus.Reset();
        Assert.True(bus.Read(0x8000) == 0x1234 && bus.Read(0x123) == 0,
            "Reset clears RAM while preserving boot ROM.");
        Assert.True(bus.Palette.All(value => value == 0) && bus.Sprites.All(value => value == 0),
            "Reset clears both banked video buffers.");
        Assert.True(bus.Read(0x7810) == 0 && bus.Memory[0x707f] == 1,
            "Reset restores XIP selection and the reference display default.");
        Assert.ThrowsAny<ArgumentException>(() => new MemoryBus(new byte[1]));
        Assert.True(new MemoryBus().Read(0x9000) == 0xffff, "Absent flash reads as all ones.");
    }

    [Fact]
    public void SpiCommandsClockAndDrainTheReceiveFifo()
    {
        var bus = new MemoryBus();
        Command(bus, 0x9f, 3);
        Assert.True(Pop(bus) == 0x20c2 && Pop(bus) == 0x17, "JEDEC bytes use little-endian FIFO words and a zero odd tail.");
        Assert.True((bus.Read(0x7b40) & 0x4000) != 0 && Pop(bus) == 0, "Empty FIFO sets status and returns zero.");
        Command(bus, 0x9f, 65535);
        Assert.True(bus.Spi.ReceiveCount == 32, "Receive FIFO stores at most 32 bytes.");
        for (int i = 0; i < 16; i++)
        {
            Pop(bus);
        }
        bus.Write(0x7b45, 0);
        Assert.True(Pop(bus) == 0x17, "Automatic clocks stop at 512 transfers even when the FIFO fills earlier.");
        Command(bus, 0x9f, 3);
        ushort cached = bus.Read(0x7b46);
        Assert.True(bus.Read(0x7b46) == cached && bus.Spi.ReceiveCount == 3,
            "Data-register reads do not pop bytes; writes perform the pop.");
        Command(bus, 0x35, 0);
        Assert.True(bus.Spi.ReceiveCount == 0, "New commands clear the old FIFO.");
        bus.Reset();
        Assert.True(bus.Spi.ReceiveCount == 0 && (bus.Read(0x7b40) & 0x4000) != 0, "Reset drains the controller FIFO.");
    }

    private static void Command(MemoryBus bus, byte command, ushort count)
    {
        bus.Write(0x7b42, 0x1000);
        bus.Write(0x7b48, count);
        bus.Write(0x7b41, command);
    }

    private static ushort Pop(MemoryBus bus)
    {
        bus.Write(0x7b46, 0);
        return bus.Read(0x7b46);
    }
}
