// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Machine services the CPU run loop calls on infrequent events. Everything
/// per instruction (fetch, execute, timing, interrupt sampling, cycle and
/// instruction counting) stays inside the loop.
/// </summary>
internal interface ICpuHost
{
    /// <summary>Pending cycles reached <see cref="UnspCpu.EventCycleBudget"/>: convert them to machine time.</summary>
    void OnCycleBudgetReached();

    /// <summary>The completed instruction wrote a clock register: apply the new frequency.</summary>
    void OnClockChanged();

    /// <summary>An interrupt was entered after the instruction; its cycles are already pending.</summary>
    void OnInterruptEntered(int entryCycles);

    /// <summary>
    /// The completed instruction is observed for loop fast-forward: it took a
    /// backward branch, or a loop iteration is being recorded.
    /// </summary>
    void ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction);

    /// <summary>Execution reached the boot region of an independent boot without a BIOS.</summary>
    void OnEmptyBootRegion(uint address);
}
