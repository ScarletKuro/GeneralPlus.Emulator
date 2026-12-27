// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

public sealed partial class DebugSession
{
    /// <summary>Observes DMA until disposed, beside any observer already attached.</summary>
    private Subscription ObserveDma(Action<DmaAccess> observer, bool attach)
    {
        if (!attach)
        {
            return new Subscription(static () => { });
        }
        Action<DmaAccess>? previous = MachineInspector.ExchangeDmaObserver(Machine, null);
        MachineInspector.ExchangeDmaObserver(Machine, previous + observer);
        return new Subscription(() => MachineInspector.ExchangeDmaObserver(Machine, previous));
    }

    /// <summary>Observes the interrupts the CPU enters until disposed; the machine's own handler stays attached.</summary>
    private Subscription ObserveInterrupts(Action<int> observer)
    {
        Action<int>? previous = Machine.Cpu.InterruptAcknowledged;
        Machine.Cpu.InterruptAcknowledged = previous + observer;
        return new Subscription(() => Machine.Cpu.InterruptAcknowledged = previous);
    }

    private static HardwareEvent? DmaHit(MemoryWatchpoint[] points, IMachine machine, DmaAccess dma, uint instruction)
    {
        // A paced word moves when its device needs it, whatever the CPU executes then.
        return MachineInspector.CpuAddress(machine, dma.Address) is uint address
            ? Hit(points, machine, dma.Paced ? null : instruction, address, dma.Value, dma.Write, dma)
            : null;
    }

    /// <summary>The access as the first watchpoint it hits sees it, by either CPU address of the word; null when it hits none.</summary>
    private static HardwareEvent? Hit(MemoryWatchpoint[] points, IMachine machine, uint? instruction, uint address, ushort value, bool write,
        DmaAccess? dma = null)
    {
        uint? alias = MachineInspector.CpuAlias(machine, address);
        foreach (MemoryWatchpoint point in points)
        {
            if (point.Matches(address, value, write))
            {
                return new HardwareEvent(machine.Cycles, instruction, address, value, write, dma);
            }
            if (alias is uint other && point.Matches(other, value, write))
            {
                return new HardwareEvent(machine.Cycles, instruction, other, value, write, dma);
            }
        }
        return null;
    }

    private sealed class Subscription(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
