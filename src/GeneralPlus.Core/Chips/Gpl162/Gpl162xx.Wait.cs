// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private const uint WaitControl = 0x780c;
    private const ushort WaitKey = 0x5005;

    /// <summary>
    /// Whether the CPU has stopped until its next interrupt; peripherals keep
    /// running. The control word holds the key meanwhile, so saves carry the state.
    /// </summary>
    public bool Waiting => _memory[WaitControl] == WaitKey;

    private void MapWaitRegister(RegisterMap map)
    {
        map.MapWrite(WaitControl, WriteWaitControl);
    }

    private void WriteWaitControl(uint address, ushort old, ushort value)
    {
        if (value == WaitKey)
        {
            _memory[WaitControl] = WaitKey;
            Cpu.StopRequested = true;
        }
    }

    /// <summary>Move to the next peripheral edge while the CPU is stopped; a waiting one wakes if it takes an interrupt.</summary>
    private void AdvanceStopped()
    {
        _loops.Cancel();
        if (Sleeping)
        {
            Cpu.PendingCycles = Math.Max(Cpu.PendingCycles, Cpu.EventCycleBudget);
            ProcessEdges();
            return;
        }
        // An interrupt may already be pending when WAIT is written.
        int entry = Cpu.SampleInterrupts(ignoreReturnDelay: true);
        if (entry == 0)
        {
            Cpu.PendingCycles = Math.Max(Cpu.PendingCycles, Cpu.EventCycleBudget);
            ProcessEdges();
            entry = Cpu.SampleInterrupts(ignoreReturnDelay: true);
        }
        if (entry == 0)
        {
            return;
        }
        Cpu.PendingCycles += entry;
        EnterInterrupt();
    }

    // The interrupt may arrive during the instruction that writes WAIT, before the CPU has stopped.
    private void EnterInterrupt()
    {
        if (Waiting)
        {
            _memory[WaitControl] = 0;
        }
        if (Cpu.PendingCycles >= Cpu.EventCycleBudget)
        {
            ProcessEdges();
        }
    }
}
