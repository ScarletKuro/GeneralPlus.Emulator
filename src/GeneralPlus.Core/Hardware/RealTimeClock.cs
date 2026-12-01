// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
namespace GeneralPlus.Core.Hardware;

public sealed partial class RealTimeClock
{
    public const ulong TicksPerSecond = 32768;
    private const ulong MaximumCounter = (1UL << 48) - 1;

    public byte[] Registers { get; } = new byte[256];
    public ulong Ticks { get; private set; }
    public ulong CycleRemainder { get; private set; }

    public void ResetPhase()
    {
        // A machine reset preserves the battery-backed counter and registers.
        CycleRemainder = 0;
    }

    public byte? Request(ushort request, byte address, byte value)
    {
        if ((request & 1) != 0)
        {
            if (address == 0x40)
            {
                Registers[address] &= value;
            }
            else
            {
                Registers[address] = value;
            }

            if (address == 0x15)
            {
                Ticks = 0;
                for (int i = 0; i < 6; i++)
                {
                    Ticks |= (ulong)Registers[0x10 + i] << (i * 8);
                }
            }
        }

        if ((request & 2) == 0)
        {
            return null;
        }
        if (address >= 0x30 && address <= 0x35)
        {
            return (byte)(Ticks >> ((address - 0x30) * 8));
        }
        if (address == 0)
        {
            return (byte)(Registers[0] & 0x1c);
        }
        if (address == 1)
        {
            return 1;
        }

        return Registers[address];
    }

    public bool AdvanceCycles(ulong cycles, bool sleeping)
    {
        CycleRemainder = unchecked(CycleRemainder + cycles * TicksPerSecond);
        bool wake = AdvanceTicks(CycleRemainder / Gpl951xx.TimebaseHz, sleeping);
        CycleRemainder %= Gpl951xx.TimebaseHz;
        return wake;
    }

    /// <summary>Master ticks until the counter next sets an interrupt flag (half second or alarm).</summary>
    public ulong CyclesUntilFlagEdge()
    {
        ulong ticks = 16384 - Ticks % 16384;
        ulong alarm = Alarm;
        if (alarm > Ticks)
        {
            ticks = Math.Min(ticks, alarm - Ticks);
        }
        ulong required = ticks * Gpl951xx.TimebaseHz;
        ulong cycles = (required - CycleRemainder) / TicksPerSecond;
        return (required - CycleRemainder) % TicksPerSecond == 0 ? cycles : cycles + 1;
    }

    private ulong Alarm
    {
        get
        {
            ulong alarm = 0;
            for (int i = 0; i < 6; i++)
            {
                alarm |= (ulong)Registers[0x20 + i] << (i * 8);
            }
            return alarm;
        }
    }

    public bool AdvanceSeconds(ulong seconds, bool sleeping)
    {
        if (Ticks > MaximumCounter || seconds > (MaximumCounter - Ticks) / TicksPerSecond)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Offline time exceeds RTC counter range.");
        }

        return AdvanceTicks(seconds * TicksPerSecond, sleeping);
    }

    private bool AdvanceTicks(ulong ticks, bool sleeping)
    {
        ulong previous = Ticks;
        Ticks = unchecked(Ticks + ticks);
        if (previous / TicksPerSecond != Ticks / TicksPerSecond)
        {
            Registers[0x40] |= 1;
        }
        if (previous / 16384 != Ticks / 16384)
        {
            Registers[0x40] |= 8;
        }

        ulong alarm = Alarm;
        if (alarm != 0 && previous < alarm && Ticks >= alarm)
        {
            Registers[0x40] |= 2;
        }

        return sleeping && (Registers[0x50] & 4) != 0
            && (Registers[0x40] & Registers[0x50] & 0x0b) != 0;
    }
}
