// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp. GPL951xx reference copyright David Haywood.
namespace GeneralPlus.Core.Chips.Gpl951;

/// <summary>
/// Battery-backed real-time clock: a 48-bit counter at 32768 Hz with alarm,
/// flag and wake-enable registers, reached through the SoC's RTC request
/// registers at 0x79f1-0x79f5.
/// </summary>
/// <remarks>
/// The counter starts over at zero after its last value, as its six byte registers show it. What
/// the chip does then is not documented; at 32768 Hz it takes 272 years unless firmware loads it.
/// </remarks>
public sealed partial class RealTimeClock
{
    /// <summary>Counter rate: the 32768 Hz crystal.</summary>
    public const ulong TicksPerSecond = 32768;
    private const ulong MaximumCounter = (1UL << 48) - 1;

    /// <summary>
    /// The byte-addressed RTC register file: counter load at 0x10-0x15, alarm at
    /// 0x20-0x25, interrupt flags at 0x40 and wake enables at 0x50.
    /// </summary>
    public byte[] Registers { get; } = new byte[256];

    /// <summary>The register that returns the running counter's lowest byte.</summary>
    internal const byte FirstCounterRegister = 0x30;

    /// <summary>The register that returns its highest byte.</summary>
    internal const byte LastCounterRegister = 0x35;

    /// <summary>The running counter, in 32768 Hz ticks.</summary>
    public ulong Ticks { get; private set; }

    /// <summary>
    /// Elapsed master time not yet worth a whole counter tick, in units of
    /// 1/<see cref="TicksPerSecond"/> master ticks; always below <see cref="Gpl951xx.TimebaseHz"/>.
    /// </summary>
    public ulong CycleRemainder { get; private set; }

    /// <summary>
    /// Discard the sub-tick phase on a machine reset; the battery-backed
    /// counter and registers are preserved.
    /// </summary>
    public void ResetPhase()
    {
        // A machine reset preserves the battery-backed counter and registers.
        CycleRemainder = 0;
    }

    /// <summary>
    /// Perform one access requested through the SoC's RTC request register.
    /// A write to the flag register clears the bits written as zero; a write to
    /// 0x15 loads the counter from 0x10-0x15. Reads of 0x30-0x35 return the counter.
    /// </summary>
    /// <param name="request">Request bits: bit 0 writes, bit 1 reads.</param>
    /// <param name="address">RTC register address.</param>
    /// <param name="value">Byte to write when bit 0 is set.</param>
    /// <returns>The byte read when bit 1 is set; otherwise null.</returns>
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
        if (address is >= FirstCounterRegister and <= LastCounterRegister)
        {
            return (byte)(Ticks >> ((address - FirstCounterRegister) * 8));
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

    /// <summary>Advance the counter by elapsed machine time, raising second, half-second and alarm flags.</summary>
    /// <param name="cycles">Elapsed master ticks at <see cref="Gpl951xx.TimebaseHz"/>.</param>
    /// <param name="sleeping">Whether the system is sleeping and can be woken.</param>
    /// <returns>True when a raised flag with its wake-up enabled should wake the sleeping system.</returns>
    public bool AdvanceCycles(ulong cycles, bool sleeping)
    {
        CycleRemainder = unchecked(CycleRemainder + (cycles * TicksPerSecond));
        bool wake = AdvanceTicks(CycleRemainder / Gpl951xx.TimebaseHz, sleeping);
        CycleRemainder %= Gpl951xx.TimebaseHz;
        return wake;
    }

    /// <summary>Master ticks until the counter next sets an interrupt flag (half second or alarm).</summary>
    public ulong CyclesUntilFlagEdge()
    {
        ulong ticks = 16384 - (Ticks % 16384);
        if (TicksUntilAlarm() is { } alarm)
        {
            ticks = Math.Min(ticks, alarm);
        }
        return CyclesUntilTicks(ticks);
    }

    /// <summary>What the counter will show once the given master ticks have passed.</summary>
    public ulong TicksAfter(ulong cycles)
    {
        return unchecked(Ticks + ((CycleRemainder + (cycles * TicksPerSecond)) / Gpl951xx.TimebaseHz)) & MaximumCounter;
    }

    /// <summary>The fewest master ticks after which the counter shows a value it has yet to reach.</summary>
    internal ulong CyclesUntilCount(ulong count)
    {
        return CyclesUntilTicks((count - Ticks) & MaximumCounter);
    }

    /// <summary>The fewest master ticks after which the counter has advanced by at least the given ticks.</summary>
    public ulong CyclesUntilTicks(ulong ticks)
    {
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

    // Null without an alarm, and when the counter is at it: it was raised on the way there.
    private ulong? TicksUntilAlarm()
    {
        ulong alarm = Alarm;
        ulong ticks = (alarm - Ticks) & MaximumCounter;
        return alarm == 0 || ticks == 0 ? null : ticks;
    }

    /// <summary>Advance the counter by whole seconds, as for time spent powered off.</summary>
    /// <param name="seconds">Seconds to add.</param>
    /// <param name="sleeping">Whether the system is sleeping and can be woken.</param>
    /// <returns>True when a raised flag with its wake-up enabled should wake the sleeping system.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The time is longer than the counter's whole range.</exception>
    public bool AdvanceSeconds(ulong seconds, bool sleeping)
    {
        if (seconds > MaximumCounter / TicksPerSecond)
        {
            throw new ArgumentOutOfRangeException(nameof(seconds), "Offline time exceeds RTC counter range.");
        }

        return AdvanceTicks(seconds * TicksPerSecond, sleeping);
    }

    private bool AdvanceTicks(ulong ticks, bool sleeping)
    {
        ulong previous = Ticks;
        ulong reached = previous + ticks;
        ulong? alarm = TicksUntilAlarm();
        Ticks = reached & MaximumCounter;
        if (previous / TicksPerSecond != reached / TicksPerSecond)
        {
            Registers[0x40] |= 1;
        }
        if (previous / 16384 != reached / 16384)
        {
            Registers[0x40] |= 8;
        }

        if (alarm <= ticks)
        {
            Registers[0x40] |= 2;
        }

        return sleeping && (Registers[0x50] & 4) != 0
            && (Registers[0x40] & Registers[0x50] & 0x0b) != 0;
    }
}
