// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// The instruction loop. It owns everything done per instruction: fetch,
/// execute, timing, cycle and instruction counting and interrupt sampling.
/// The program counter is a local passed through the instruction handlers,
/// so it stays in a host register for the whole run. The machine is called
/// through <see cref="ICpuHost"/> only on infrequent events.
/// </summary>
public sealed partial class UnspCpu
{
    /// <summary>CPU cycles executed but not yet converted to machine time.</summary>
    internal long PendingCycles;

    /// <summary>Pending cycles at which the host must be called (the next peripheral edge).</summary>
    internal long EventCycleBudget = long.MaxValue;

    /// <summary>Set by the host when an instruction wrote a clock register.</summary>
    internal bool ClockChangePending;

    /// <summary>Set by the host to end the current run after the executing instruction.</summary>
    internal bool StopRequested;

    /// <summary>Set by the host while every instruction must be observed (loop recording).</summary>
    internal bool ObserveEveryInstruction;

    /// <summary>
    /// Set by the host when the boot region holds no code (independent boot).
    /// No blocks start there then, so execution there reaches the trap.
    /// </summary>
    internal bool TrapEmptyBootRegion
    {
        get;
        set
        {
            if (field != value)
            {
                field = value;
                InvalidateDecodedBlocks();
            }
        }
    }

    internal ulong InstructionCount;

    /// <summary>Instructions fetched from the flash window up (game code rather than BIOS).</summary>
    internal ulong RomInstructionCount;

    /// <summary>Execute and sample one instruction on a CPU without a machine.</summary>
    public int Step()
    {
        bool started = !_executing;
        if (started)
        {
            BeginExecution();
        }
        long before = PendingCycles;
        Run(StandaloneHost.Instance, observeLoops: false, maximumInstructions: 1);
        if (started)
        {
            EndExecution();
        }
        return (int)(PendingCycles - before);
    }

    /// <summary>
    /// Run instructions until the host requests a stop, or for at most the
    /// given count. Requires <see cref="BeginExecution"/>.
    /// </summary>
    /// <remarks>
    /// Host calls go through non-inlined helpers. Profile-guided
    /// devirtualization would otherwise inline the machine's scheduler and
    /// loop recorder here, and the loop would no longer keep the program
    /// counter in a register. For the same reason there is no exception
    /// handler: exceptions from execution are fatal emulation errors.
    /// </remarks>
    internal void Run(ICpuHost host, bool observeLoops, int maximumInstructions = int.MaxValue)
    {
        StopRequested = false;
        // Bus accesses during the run belong to its instructions. An exception
        // leaves this set; Reset clears it.
        ExecutingInstruction = true;
        uint pc = _pc;
        // Blocks skip per-instruction checks, so they never run when a caller
        // limits the instruction count (single stepping).
        bool blocks = maximumInstructions == int.MaxValue && _memoryObservation is null;
        for (int executed = 0; executed < maximumInstructions && !StopRequested; executed++)
        {
            int cycles;
            ulong romInstruction;
            DecodedBlock? block = blocks && BlocksAllowed ? FindBlock(pc) : null;
            if (block is not null && PendingCycles + block.MaximumCycles < EventCycleBudget && !InterruptAcceptable())
            {
                int count;
                if (_compiler is not null && UseCompiled(block))
                {
                    // Generated code may chain into later blocks: the last one run decides.
                    pc = RunCompiledBlock(block, pc, observeLoops, out cycles, out count, out romInstruction);
                }
                else
                {
                    pc = ExecuteBlock(block, pc, out cycles, out count);
                    romInstruction = block.RomInstruction;
                }
                executed += count - 1;
            }
            else if (block is not null && !InterruptAcceptable())
            {
                // The block may cross the next edge: run it up to there.
                int count;
                pc = ExecuteBlockUntilEvent(block, pc, out cycles, out count);
                executed += count - 1;
                romInstruction = block.RomInstruction;
            }
            else if (ObserveEveryInstruction && blocks && !_specialFetches && pc < _codeWindowStart && FindCachedBlock(pc) is { } recorded
                && !InterruptAcceptable())
            {
                // The host records a loop iteration: its decoded blocks run, reporting every instruction.
                int count;
                pc = ExecuteBlockRecording(host, recorded, pc, out cycles, out count);
                executed += count - 1;
                romInstruction = recorded.RomInstruction;
            }
            else
            {
                if (TrapEmptyBootRegion && pc - _bootRomStart < _bootRomSize)
                {
                    ReportEmptyBootRegion(host, pc);
                }

                uint address = pc;
                cycles = ExecuteInstruction(ref pc);
                PendingCycles += cycles;
                InstructionCount++;
                // Branch-free: execution alternating between BIOS and game code
                // would otherwise mispredict. Addresses are 22-bit, so the
                // subtraction sets bit 31 exactly from the flash window up.
                romInstruction = (_lastBiosAddress - address) >> 31;
                RomInstructionCount += romInstruction;
            }

            if (ClockChangePending)
            {
                ReportClockChange(host, pc);
            }
            // Peripherals see the elapsed instruction before interrupts are
            // sampled, so a timer expiring during it is taken immediately.
            if (PendingCycles >= EventCycleBudget)
            {
                ReportCycleBudgetReached(host, pc);
            }
            int entry = 0;
            if (State.PendingInterrupts != 0)
            {
                entry = TakeInterrupt(host, pc);
                // Interrupt entry moves the program counter to the vector.
                pc = _pc;
            }
            if (observeLoops && (ObserveEveryInstruction || (BackwardBranchTaken && entry == 0 && !IsLoopMuted(pc))))
            {
                ReportLoopInstruction(host, pc, cycles, entry, romInstruction);
            }
        }
        _pc = pc;
        ExecutingInstruction = false;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReportEmptyBootRegion(ICpuHost host, uint pc)
    {
        _pc = pc;
        host.OnEmptyBootRegion(pc);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReportClockChange(ICpuHost host, uint pc)
    {
        _pc = pc;
        host.OnClockChanged();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReportCycleBudgetReached(ICpuHost host, uint pc)
    {
        _pc = pc;
        host.OnCycleBudgetReached();
    }

    /// <summary>
    /// Sample pending interrupts after an instruction; returns the entry cycles,
    /// or 0. The program counter field holds the next instruction afterwards.
    /// </summary>
    /// <remarks>
    /// The program counter is passed by value: a reference would make the JIT
    /// keep the run loop's copy in memory instead of a register.
    /// </remarks>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private int TakeInterrupt(ICpuHost host, uint pc)
    {
        _pc = pc;
        int entry = SampleInterrupts();
        if (entry != 0)
        {
            PendingCycles += entry;
            host.OnInterruptEntered(entry);
        }
        return entry;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ReportLoopInstruction(ICpuHost host, uint pc, int cycles, int entryCycles, ulong romInstruction)
    {
        _pc = pc;
        host.ObserveLoopInstruction(cycles, entryCycles, romInstruction);
    }

    /// <summary>Fetch, execute and time the instruction at the program counter.</summary>
    /// <remarks>Inlined into the loop so the program counter stays in a register.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int ExecuteInstruction(ref uint pc)
    {
        _instructionAccess = 0;
        _memoryWaits = 0;
        ushort op = ReadInstructionWord(pc);
        _instructionTiming = BaseTimings[op];
        if (_instructionTiming.Cycles == 0)
        {
            _instructionTiming.Cycles = checked((byte)MulsCycles(op));
        }
        else if (op == 0x9a98 && InterruptReturnPopsFr)
        {
            _instructionTiming.Cycles = 3;
        }
        uint bankBefore = State.Bank;
        unsafe
        {
            pc = InstructionHandlers[op](this, op, (pc + 1) & ProgramCounterMask);
        }
        int cycles = FinishInstructionTiming(bankBefore, pc);
        DefersInterruptSample = op == 0x9a98;
        return cycles;
    }

    /// <summary>Host for a CPU used without a machine.</summary>
    private sealed class StandaloneHost : ICpuHost
    {
        public static readonly StandaloneHost Instance = new();

        public void OnCycleBudgetReached()
        {
        }

        public void OnClockChanged()
        {
        }

        public void OnInterruptEntered(int entryCycles)
        {
        }

        public void ObserveLoopInstruction(int cycles, int entryCycles, ulong romInstruction)
        {
        }

        public void OnEmptyBootRegion(uint address)
        {
        }
    }
}
