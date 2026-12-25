// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

// Firmware switches a device off by putting the chip to sleep, which stops all its clocks.
public sealed partial class Gpl162xx
{
    private const uint SleepControl = 0x780e;
    private const ushort SleepKey = 0xa00a;

    /// <summary>
    /// Whether firmware has switched the chip off until a reset. The CPU and the peripherals
    /// stand still; time passes only for the host, with a dark screen and no sound. The
    /// control word holds the key meanwhile, so saves carry the state.
    /// </summary>
    public bool Sleeping => _memory[SleepControl] == SleepKey;

    private void MapSleepRegister(RegisterMap map)
    {
        map.MapWrite(SleepControl, WriteSleepControl);
    }

    private void WriteSleepControl(uint address, ushort old, ushort value)
    {
        if (value != SleepKey)
        {
            return;
        }
        AdvancePeripherals();
        _memory[SleepControl] = SleepKey;
        ReevaluateEdges();
        Cpu.StopRequested = true;
    }

    /// <summary>Lets time pass for the host alone: silent samples, and input it moves by the clock.</summary>
    private void AdvanceAsleep()
    {
        _timerTime = Cpu.PendingCycles;
        while (_soundTime + CyclesPerSample <= Cpu.PendingCycles)
        {
            _soundTime += CyclesPerSample;
            SampleInputs?.Invoke((ulong)_soundTime);
            Audio.Add(0);
            Audio.Add(0);
        }
    }
}
