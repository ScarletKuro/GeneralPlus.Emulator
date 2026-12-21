// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Timers;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    // CCP control bits 15-14 select PWM output (C_PWM_En in GPL951_Body.h).
    private const ushort PwmMode = 0xc000;

    /// <summary>
    /// Called on every change to timer A–D's PWM configuration (timer control,
    /// CCP control, preload or duty), on the emulation thread. Boards that route
    /// a PWM pin to something outside the chip, such as a speaker, follow it here;
    /// the emulated machine does not depend on it.
    /// </summary>
    public Action<PwmOutput>? PwmOutputChanged { get; set; }

    /// <summary>Timer A–D's current PWM output.</summary>
    /// <param name="timer">Timer A–D as 0–3.</param>
    public PwmOutput PwmOutputOf(int timer)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(timer);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(timer, 3);
        int address = TimerBase(timer);
        ushort control = _memory[address];
        bool enabled = (control & 0x2000) != 0 && (_memory[address + 1] & PwmMode) == PwmMode;
        ulong countHz = TimerClock.SourceHz(control, SystemClockHz) / TimerDivider(timer, control);
        return new PwmOutput(timer, Cycles, enabled, countHz,
            (uint)(65536 - _memory[TimerPreload(timer)]), _memory[address + 3]);
    }

    private void MapPwmRegisters(RegisterMap map)
    {
        for (int timer = 0; timer < 4; timer++)
        {
            // CCP control, preload and duty: stored as before, then reported.
            map.MapWrite((uint)(TimerBase(timer) + 1), (uint)(TimerBase(timer) + 3), (address, _, value) =>
            {
                _memory[address] = value;
                ReportPwmOutput(TimerIndex(address));
            });
        }
    }

    private void ReportPwmOutput(int timer)
    {
        if (timer is >= 0 and < 4 && PwmOutputChanged is { } changed)
        {
            changed(PwmOutputOf(timer));
        }
    }
}
