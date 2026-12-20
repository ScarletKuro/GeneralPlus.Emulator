// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics.CodeAnalysis;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Chips.Gpl951xx;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;

static partial class HardwareTests
{
    private static int _checks;

    public static void Run()
    {
        MemoryTests();
        FlashTests();
        ControllerTests();
        WideFlashTests();
        MicrophoneTests();
        PowerAndCounterTests();
        ExternalInterruptTests();
        Console.WriteLine($"PASS: {_checks} managed memory/SPI/microphone regression checks.");
    }

    private static void MemoryTests()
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
        Expect(bus.Read(0x8000) == 0x1234, "Boot ROM is little-endian.");
        bus.Write(0x8000, 0xdead);
        Expect(bus.Read(0x8000) == 0x1234, "Boot ROM writes are ignored.");
        bus.Write(0x400123, 0x5678);
        Expect(bus.Read(0x123) == 0x5678, "RAM addresses wrap at 22 bits.");
        Expect(bus.Read(0x9000) == 0x5047, "XIP uses little-endian flash words.");
        Expect(bus.Read(0x200000) == 0x3412, "Bank zero aliases the first XIP bank.");
        bus.Write(0x7810, 1);
        Expect(bus.Read(0x200000) == 0x3412, "Bank one selects the first XIP bank.");
        bus.Write(0x7810, 2);
        Expect(bus.Read(0x208000) == 0x4353, "Bank two exposes firmware save sectors.");
        bus.Write(0x9000, 0);
        Expect(bus.Read(0x9000) == 0x5047, "XIP writes are ignored.");

        bus.Write(0x7301, 0x7c00);
        bus.Write(0x703a, 4);
        bus.Write(0x7301, 0x03e0);
        Expect(bus.Read(0x7301) == 0x03e0, "Palette window selects bank one.");
        bus.Write(0x703a, 0);
        Expect(bus.Read(0x7301) == 0x7c00, "Palette banks retain their contents.");
        bus.Write(0x707e, 3);
        bus.Write(0x7401, 0xabcd);
        Expect(bus.Sprites[3073] == 0xabcd, "Sprite bank selects a 1024-word window.");
        bus.Write(0x7070, 0x123);
        bus.Write(0x7071, 1023);
        bus.Write(0x7072, 1);
        Expect(bus.Sprites[4095] == 0x5678 && bus.Sprites[1023] == 0 && bus.Read(0x7072) == 0,
            "Sprite copy honors the selected bank, clips at its end and clears its length register.");

        ExpectThrows<NotSupportedException>(() => bus.Read(0x79f4), "Unported peripheral reads fail explicitly.");
        ExpectThrows<NotSupportedException>(() => bus.Write(0x79f4, 9), "Unported peripheral writes fail explicitly.");
        Expect(bus.Memory[0x79f4] == 0, "Rejected peripheral writes do not change backing memory.");
        bus.Registers.Declare(0x79f4, 0x79f4, RegisterTiming.None);
        bus.Registers.MapRead(0x79f4, address => (ushort)(address ^ 0x55));
        Expect(bus.Read(0x79f4) == (0x79f4 ^ 0x55), "Unported reads can be connected to the SoC.");
        bool callbackMatched = false;
        bus.Registers.MapWrite(0x79f4, (address, old, value) =>
        {
            callbackMatched = address == 0x79f4 && old == 0 && value == 9 && bus.Memory[address] == 9;
        });
        bus.Write(0x79f4, 9);
        Expect(callbackMatched, "SoC write callback receives old/new values after the backing write.");

        var cpu = new UnspCpu(bus, Gpl951xx.MemoryLayout);
        cpu.Reset();
        Expect(cpu.ProgramCounter == 0x8000, "CPU reset fetches its vector through the bus.");
        bus.Reset();
        Expect(bus.Read(0x8000) == 0x1234 && bus.Read(0x123) == 0,
            "Reset clears RAM while preserving boot ROM.");
        Expect(bus.Palette.All(value => value == 0) && bus.Sprites.All(value => value == 0),
            "Reset clears both banked video buffers.");
        Expect(bus.Read(0x7810) == 0 && bus.Memory[0x707f] == 1,
            "Reset restores XIP selection and the reference display default.");
        ExpectThrows<ArgumentException>(() => new MemoryBus(new byte[1]), "Incorrect boot ROM size is rejected.");
        ExpectThrows<ArgumentException>(() => new SpiFlash(new byte[1]), "Incorrect flash size is rejected.");
        Expect(new MemoryBus().Read(0x9000) == 0xffff, "Absent flash reads as all ones.");
    }

    private static void FlashTests()
    {
        var source = new byte[SpiFlash.Capacity];
        Array.Fill(source, (byte)255);
        var flash = new SpiFlash(source);
        flash.Begin(2);
        Address(flash, 0xfe);
        flash.Transfer(0);
        Expect(!flash.Dirty && flash.Data.Span[0xfe] == 255, "Programming requires write-enable.");
        flash.Begin(6);
        flash.Begin(2);
        Address(flash, 0xfe);
        flash.Transfer(0xa5);
        flash.Transfer(0x5a);
        flash.Transfer(0x42);
        Expect(flash.Data.Span[0xfe] == 0xa5 && flash.Data.Span[0xff] == 0x5a && flash.Data.Span[0] == 0x42,
            "Page programming wraps inside its 256-byte page.");
        Expect(flash.Dirty && flash.CaptureState().WriteEnabled,
            "Page programming marks flash dirty; write-enable holds until the program ends.");
        flash.Begin(5);
        Expect(!flash.CaptureState().WriteEnabled, "Ending a page program clears write-enable, as on the chip.");
        flash.Begin(2);
        Address(flash, 0xfe);
        flash.Transfer(0);
        Expect(flash.Data.Span[0xfe] == 0xa5, "A program without a new write-enable is ignored.");
        flash.Begin(6);
        flash.Begin(2);
        Address(flash, 0xfe);
        flash.Transfer(0x0f);
        Expect(flash.Data.Span[0xfe] == 0x05, "Programming only clears bits.");
        Expect(source[0xfe] == 255 && source[0] == 255, "Flash operations do not mutate the caller's source image.");
        flash.Begin(6);
        flash.Begin(0x20);
        Address(flash, 0xfe);
        Expect(flash.Data.Span[0xfe] == 255 && !flash.CaptureState().WriteEnabled,
            "Sector erase is aligned and clears write-enable.");

        flash.Begin(6);
        flash.Begin(1);
        flash.Transfer(0xa5);
        flash.Transfer(0xff);
        flash.Reset();
        flash.Begin(0x15);
        Expect(flash.Transfer(0) == 0xff, "Reset preserves the second WRSR byte as configuration.");
        flash.Begin(5);
        Expect(flash.Transfer(0) == 0xa4, "Reset preserves the first WRSR byte as masked status while clearing write-enable.");
        Expect(flash.Dirty, "Reset preserves the pending flash save.");

        var empty = new SpiFlash();
        empty.Begin(6);
        empty.Begin(0xd8);
        Address(empty, 0x7fffff);
        Expect(empty.Dirty && empty.Data.IsEmpty, "Empty flash erase preserves the reference dirty behavior.");
    }

    private static void ControllerTests()
    {
        var bus = new MemoryBus();
        Command(bus, 0x9f, 3);
        Expect(Pop(bus) == 0x20c2 && Pop(bus) == 0x17, "JEDEC bytes use little-endian FIFO words and a zero odd tail.");
        Expect((bus.Read(0x7b40) & 0x4000) != 0 && Pop(bus) == 0, "Empty FIFO sets status and returns zero.");
        Command(bus, 0x9f, 65535);
        Expect(bus.Spi.ReceiveCount == 32, "Receive FIFO stores at most 32 bytes.");
        for (int i = 0; i < 16; i++)
        {
            Pop(bus);
        }
        bus.Write(0x7b45, 0);
        Expect(Pop(bus) == 0x17, "Automatic clocks stop at 512 transfers even when the FIFO fills earlier.");
        Command(bus, 0x9f, 3);
        ushort cached = bus.Read(0x7b46);
        Expect(bus.Read(0x7b46) == cached && bus.Spi.ReceiveCount == 3,
            "Data-register reads do not pop bytes; writes perform the pop.");
        Command(bus, 0x35, 0);
        Expect(bus.Spi.ReceiveCount == 0, "New commands clear the old FIFO.");
        bus.Reset();
        Expect(bus.Spi.ReceiveCount == 0 && (bus.Read(0x7b40) & 0x4000) != 0, "Reset drains the controller FIFO.");
    }

    private static void Address(SpiFlash flash, uint address)
    {
        flash.Transfer((byte)(address >> 16));
        flash.Transfer((byte)(address >> 8));
        flash.Transfer((byte)address);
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

    private static void Expect([DoesNotReturnIf(false)] bool condition, string message)
    {
        _checks++;
        if (!condition)
        {
            throw new Exception(message);
        }
    }

    private static void ExpectThrows<T>(Action action, string message) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            _checks++;
            return;
        }

        throw new Exception(message);
    }
}
