// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl16238B
{
    private readonly ChipLoopFastForward _loops;
    // Sees the CPU's data accesses while a loop iteration is recorded.
    private IBusAccessObserver? _accessObserver;

    /// <inheritdoc/>
    public ulong SkippedLoopInstructions => _loops.SkippedInstructions;

    /// <inheritdoc/>
    public LoopRecordingStatistics LoopRecordings => _loops.Recordings;

    /// <summary>What <see cref="LoopFastForward"/> must know about this chip.</summary>
    /// <remarks>
    /// Only loops that access no register are skipped: none has been shown
    /// to be safe to repeat. Such a loop never brings timers or sound up to date,
    /// executed or skipped, so they next advance at the edge with the same
    /// memory contents and need no bound of their own. Loops that count in
    /// memory are not skipped either: code runs from the same memory as
    /// data, which <see cref="LoopValueFlow"/> cannot tell apart.
    /// </remarks>
    private sealed class ChipLoopFastForward(Gpl16238B machine)
        : LoopFastForward(machine.Cpu, machine._memory, UnspCpu.ProgramCounterMask + 1, valueFlow: null)
    {
        // Pending cycles are machine time on this chip, and every edge can raise an interrupt.
        protected override ulong NextVisibleEdge => (ulong)machine.Cpu.EventCycleBudget;

        protected override ushort Peek(uint address) => machine.Peek(address);

        protected override void Observe(IBusAccessObserver? observer) => machine._accessObserver = observer;

        protected override long CyclesUntilLimit(out bool reachesVisibleEdge)
        {
            reachesVisibleEdge = true;
            return machine.Cpu.EventCycleBudget - machine.Cpu.PendingCycles;
        }
    }
}
