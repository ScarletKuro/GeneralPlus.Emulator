// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics;

/// <summary>Reads what diagnostics need from any chip without side effects.</summary>
internal static class MachineInspector
{
    private const uint InternalWords = 0x10000;

    /// <summary>The board's persistent storage: SPI flash, or the serial EEPROM beside NAND.</summary>
    public static ReadOnlySpan<byte> Storage(IMachine machine) => machine switch
    {
        Gpl951xx chip => chip.Bus.Flash.Data.Span,
        Gpl16238B chip => chip.Eeprom is { } eeprom ? eeprom.Contents : [],
        _ => throw Unsupported()
    };

    /// <summary>Real-time clock ticks; zero on a chip without the clock.</summary>
    public static ulong RtcTicks(IMachine machine) => machine is Gpl951xx chip ? chip.Rtc.Ticks : 0;

    /// <summary>A copy of the 64 K words of RAM, register words and vectors inside the chip.</summary>
    public static ushort[] InternalMemory(IMachine machine) => machine switch
    {
        Gpl951xx chip => (ushort[])chip.Bus.Memory.Clone(),
        Gpl16238B chip => chip.Memory[..(int)InternalWords].ToArray(),
        _ => throw Unsupported()
    };

    /// <summary>A copy of palette RAM.</summary>
    public static ushort[] Palette(IMachine machine) => machine switch
    {
        Gpl951xx chip => (ushort[])chip.Bus.Palette.Clone(),
        Gpl16238B chip => chip.Palette.ToArray(),
        _ => throw Unsupported()
    };

    /// <summary>A copy of sprite RAM.</summary>
    public static ushort[] Sprites(IMachine machine) => machine switch
    {
        Gpl951xx chip => (ushort[])chip.Bus.Sprites.Clone(),
        Gpl16238B chip => chip.Sprites.ToArray(),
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
            case Gpl16238B chip:
                previous = chip.RegisterAccessed;
                chip.RegisterAccessed = observer;
                return previous;
            default:
                throw Unsupported();
        }
    }

    private static NotSupportedException Unsupported() => new("Diagnostics do not support this machine.");
}
