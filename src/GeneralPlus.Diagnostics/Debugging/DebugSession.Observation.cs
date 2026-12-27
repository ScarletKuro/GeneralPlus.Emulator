// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

public sealed partial class DebugSession
{
    /// <summary>Observes DMA until disposed, beside any observer already attached.</summary>
    private Subscription ObserveDma(Action<DmaWord> observer, bool attach)
    {
        if (!attach)
        {
            return new Subscription(static () => { });
        }
        Action<DmaWord>? previous = MachineInspector.ExchangeDmaObserver(Machine, null);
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

    private HardwareEvent? DmaHit(MemoryWatchpoint point, DmaWord word, uint instruction)
    {
        // A paced word moves when its device needs it, whatever the CPU executes then.
        uint? starter = word.Paced ? null : instruction;
        if (MachineInspector.CpuAddress(Machine, word.Source) is uint source && point.Matches(source, word.Value, write: false))
        {
            return new HardwareEvent(Machine.Cycles, starter, source, word.Value, Write: false, word);
        }
        if (MachineInspector.CpuAddress(Machine, word.Destination) is uint destination && point.Matches(destination, word.Value, write: true))
        {
            return new HardwareEvent(Machine.Cycles, starter, destination, word.Value, Write: true, word);
        }
        return null;
    }

    private sealed class Subscription(Action end) : IDisposable
    {
        public void Dispose() => end();
    }
}
