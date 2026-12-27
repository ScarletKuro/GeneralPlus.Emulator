// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Diagnostics;

/// <summary>Reads what diagnostics need from any chip without side effects.</summary>
internal static class MachineInspector
{
    private const uint InternalWords = 0x10000;

    /// <summary>The board's persistent storage: SPI flash, or a GPL162xx board's serial EEPROM.</summary>
    public static ReadOnlySpan<byte> Storage(IMachine machine) => machine switch
    {
        Gpl951xx chip => chip.Bus.Flash.Data.Span,
        Gpl162xx chip => chip.Eeprom is { } eeprom ? eeprom.Contents : [],
        _ => throw Unsupported()
    };

    /// <summary>Real-time clock ticks; zero on a chip without the clock.</summary>
    public static ulong RtcTicks(IMachine machine) => machine is Gpl951xx chip ? chip.Rtc.Ticks : 0;

    /// <summary>A copy of the 64 K words of RAM, register words and vectors inside the chip.</summary>
    public static ushort[] InternalMemory(IMachine machine) => machine switch
    {
        Gpl951xx chip => (ushort[])chip.Bus.Memory.Clone(),
        Gpl162xx chip => chip.Memory[..(int)InternalWords].ToArray(),
        _ => throw Unsupported()
    };

    /// <summary>A copy of palette RAM.</summary>
    public static ushort[] Palette(IMachine machine) => machine switch
    {
        Gpl951xx chip => (ushort[])chip.Bus.Palette.Clone(),
        Gpl162xx chip => chip.Palette.ToArray(),
        _ => throw Unsupported()
    };

    /// <summary>A copy of sprite RAM.</summary>
    public static ushort[] Sprites(IMachine machine) => machine switch
    {
        Gpl951xx chip => (ushort[])chip.Bus.Sprites.Clone(),
        Gpl162xx chip => chip.Sprites.ToArray(),
        _ => throw Unsupported()
    };

    /// <summary>The chip's hardware registers.</summary>
    public static RegisterMap Registers(IMachine machine) => machine switch
    {
        Gpl951xx chip => chip.Bus.Registers,
        Gpl162xx chip => chip.Registers,
        _ => throw Unsupported()
    };

    /// <summary>Exchanges the hardware register observer, returning the previous one.</summary>
    public static Action<uint, ushort, bool>? ExchangeObserver(IMachine machine, Action<uint, ushort, bool>? observer)
    {
        Action<uint, ushort, bool>? previous;
        switch (machine)
        {
            case Gpl951xx chip:
                previous = chip.Bus.RegisterAccessed;
                chip.Bus.RegisterAccessed = observer;
                return previous;
            case Gpl162xx chip:
                previous = chip.RegisterAccessed;
                chip.RegisterAccessed = observer;
                return previous;
            default:
                throw Unsupported();
        }
    }

    /// <summary>Exchanges the observer of words moved by DMA, returning the previous one.</summary>
    public static Action<DmaWord>? ExchangeDmaObserver(IMachine machine, Action<DmaWord>? observer)
    {
        Action<DmaWord>? previous;
        switch (machine)
        {
            case Gpl951xx chip:
                previous = chip.DmaMoved;
                chip.DmaMoved = observer;
                return previous;
            case Gpl162xx chip:
                previous = chip.DmaMoved;
                chip.DmaMoved = observer;
                return previous;
            default:
                throw Unsupported();
        }
    }

    /// <summary>The CPU address of a word DMA addresses, or null where the CPU does not see it.</summary>
    public static uint? CpuAddress(IMachine machine, uint dmaAddress) => machine switch
    {
        Gpl951xx => Gpl951xx.CpuAddress(dmaAddress),
        Gpl162xx chip => chip.CpuAddress(dmaAddress),
        _ => throw Unsupported()
    };

    private static NotSupportedException Unsupported() => new("Diagnostics do not support this machine.");
}
