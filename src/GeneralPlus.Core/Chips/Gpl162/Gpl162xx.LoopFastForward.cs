// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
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
    /// memory contents and need no bound of their own.
    /// </remarks>
    private sealed class ChipLoopFastForward(Gpl162xx machine)
        : LoopFastForward(machine.Cpu, machine._memory, DataEnd, new LoopValueFlow(Layout, DataEnd))
    {
        private const uint DataEnd = UnspCpu.ProgramCounterMask + 1;

        // Whether the iteration used the bank window for memory other than what its addresses name.
        private bool _bankedAccess;

        public void NoteBankedAccess() => _bankedAccess = true;

        protected override void OnRecordingStarted() => _bankedAccess = false;

        protected override bool IsConclusive() => !_bankedAccess;

        // Fetching the loop's own code would use the window that way.
        protected override bool CanRecord(uint target) => !machine.UsesOtherBank(target);

        // Pending cycles are machine time on this chip, and every edge can raise an interrupt.
        protected override ulong NextVisibleEdge => (ulong)machine.Cpu.EventCycleBudget;

        protected override ushort Peek(uint address) => machine.PeekInstruction(address);

        protected override void Observe(IBusAccessObserver? observer)
        {
            machine._accessObserver = observer;
            // The observer must see internal RAM accesses, so they go through the bus.
            machine.Cpu.DirectRamWrites = observer is null;
            if (observer is null)
            {
                machine.Cpu.ResumeDirectRamReads();
            }
            else
            {
                machine.Cpu.SuspendDirectRamReads();
            }
        }

        protected override long CyclesUntilLimit(out bool reachesVisibleEdge)
        {
            reachesVisibleEdge = true;
            return machine.Cpu.EventCycleBudget - machine.Cpu.PendingCycles;
        }
    }
}
