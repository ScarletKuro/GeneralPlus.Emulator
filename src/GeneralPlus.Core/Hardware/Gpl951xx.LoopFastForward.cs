// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Hardware;

/// <summary>
/// Exact fast-forward of loops that cannot change until the next peripheral edge.
/// </summary>
/// <remarks>
/// <para>
/// Firmware commonly waits by polling: a status register, or a RAM flag set
/// by an interrupt handler. Each iteration repeats identical work until a
/// timer, timebase, display, audio or RTC edge changes what the loop reads.
/// Executing those iterations one instruction at a time is the main cost of
/// emulating such firmware at full CPU clock.
/// </para>
/// <para>
/// When a backward branch repeatedly returns to the same address, one full
/// iteration is recorded. It is a fixed point if it ends in exactly the CPU
/// state it started with (registers, flags, banks, interrupt and pipeline
/// state), leaves every RAM word it wrote with its starting value (calls may
/// rewrite stack frames along the way), wrote no register with an effect, read
/// only registers whose contents cannot change between edges and have no
/// read side effects, took no interrupt, and crossed no edge. Every further
/// iteration before the next edge would then repeat it exactly, so whole
/// iterations are skipped by adding their instruction and cycle counts,
/// stopping one iteration short of the edge. Execution resumes normally in
/// time to observe the edge, so machine state and timing are identical to
/// executing every iteration.
/// </para>
/// </remarks>
public sealed partial class Gpl951xx
{
    // Longest iteration recorded, and how many instructions to wait before
    // re-checking a loop that was not a fixed point.
    private const int LoopIterationLimit = 512;
    private const ulong LoopRetryInterval = 65536;

    private readonly LoopIterationObserver _loopObserver = new();
    private readonly CpuState _loopStartState = new();
    private readonly Dictionary<uint, ulong> _loopRetryAfter = new();
    private uint _loopTarget = uint.MaxValue;
    // Instruction count before which _loopTarget is not recorded again.
    private ulong _loopTargetRetryAfter;
    private int _loopRepeats;
    private bool _loopStartDefersInterrupts;
    private ulong _loopStartEventTime;
    private long _loopCycles;
    private int _loopInstructions;
    private ulong _loopRomInstructions;

    /// <summary>Instructions accounted by fast-forward instead of executed, since reset.</summary>
    public ulong SkippedLoopInstructions { get; private set; }

    /// <summary>Account one executed instruction while an iteration is being recorded.</summary>
    private void RecordLoopInstruction(int cycles, int entry, ulong romInstruction)
    {
        _loopCycles += cycles + entry;
        _loopInstructions++;
        _loopRomInstructions += romInstruction;
        if (entry != 0)
        {
            // An interrupt says nothing about the loop itself; look again later.
            CancelLoopRecording();
        }
        else if (_loopInstructions > LoopIterationLimit)
        {
            RejectLoop();
        }
    }

    /// <summary>A taken backward branch ends an iteration of a candidate loop.</summary>
    private void OnBackwardBranch()
    {
        uint target = Cpu.ProgramCounter;
        if (Cpu.ObserveEveryInstruction)
        {
            if (target == _loopTarget)
            {
                CompleteLoopIteration();
            }
            else
            {
                // A nested loop: the outer iteration is not a simple repetition.
                RejectLoop();
            }
            return;
        }
        if (target != _loopTarget)
        {
            _loopTarget = target;
            _loopTargetRetryAfter = _loopRetryAfter.GetValueOrDefault(target);
            _loopRepeats = 0;
        }
        _loopRepeats++;
        if (_loopRepeats >= 2 && Instructions >= _loopTargetRetryAfter)
        {
            StartLoopRecording();
        }
    }

    private void StartLoopRecording()
    {
        Cpu.WriteProgramCounterRegisters();
        Cpu.State.CopyTo(_loopStartState);
        _loopStartDefersInterrupts = Cpu.DefersInterruptSample;
        _loopStartEventTime = _nextVisibleEventTime;
        _loopCycles = 0;
        _loopInstructions = 0;
        _loopRomInstructions = 0;
        _loopObserver.Start();
        Bus.AccessObserver = _loopObserver;
        // The observer must see RAM writes, so they go through the bus.
        Cpu.DirectRamWrites = false;
        Cpu.ObserveEveryInstruction = true;
    }

    private void CompleteLoopIteration()
    {
        StopLoopRecording();
        if (_nextVisibleEventTime != _loopStartEventTime)
        {
            // An edge fell inside the iteration, which may have read values
            // from both sides of it. Inconclusive: record the next iteration.
            return;
        }
        Cpu.WriteProgramCounterRegisters();
        bool fixedPoint = _loopObserver.FixedPoint
            && _loopObserver.RestoredMemory(_memory)
            && Cpu.DefersInterruptSample == _loopStartDefersInterrupts
            && Cpu.State.Matches(_loopStartState);
        if (!fixedPoint)
        {
            PostponeLoop();
            return;
        }
        SkipLoopIterations();
    }

    /// <summary>Skip whole iterations that end at least one iteration before the next visible edge.</summary>
    private void SkipLoopIterations()
    {
        long untilEdge = (long)CpuCyclesUntil(_nextVisibleEventTime - Cycles) - Cpu.PendingCycles;
        long iterations = (untilEdge - 1) / _loopCycles - 1;
        if (iterations <= 0)
        {
            return;
        }
        Cpu.PendingCycles += iterations * _loopCycles;
        Instructions += (ulong)(iterations * _loopInstructions);
        SkippedLoopInstructions += (ulong)(iterations * _loopInstructions);
        RomInstructions += (ulong)iterations * _loopRomInstructions;
        // Skipped time may pass audio sample ticks, which nothing in the loop
        // observes; process them now in one batch.
        if (Cpu.PendingCycles >= Cpu.EventCycleBudget)
        {
            UpdateMachineTime();
        }
    }

    private void RejectLoop()
    {
        StopLoopRecording();
        PostponeLoop();
    }

    /// <summary>The current loop is not a fixed point: check it again after the retry interval.</summary>
    private void PostponeLoop()
    {
        _loopTargetRetryAfter = Instructions + LoopRetryInterval;
        _loopRetryAfter[_loopTarget] = _loopTargetRetryAfter;
        _loopRepeats = 0;
    }

    /// <summary>Abandon a recording without judging the loop (reset, restore, idle, clock change).</summary>
    private void CancelLoopRecording()
    {
        StopLoopRecording();
        _loopRepeats = 0;
    }

    private void StopLoopRecording()
    {
        Cpu.ObserveEveryInstruction = false;
        Bus.AccessObserver = null;
        Cpu.DirectRamWrites = true;
    }

    /// <summary>
    /// Registers whose writes, in this model, only store the value. The
    /// watchdog is not emulated, so clearing it has no effect; modelling it
    /// must remove it from this set.
    /// </summary>
    private static bool IsEffectFreeRegisterWrite(uint address)
    {
        return address == 0x780b; // P_WatchDog_Clear
    }

    /// <summary>Checks the bus effects of one recorded iteration.</summary>
    private sealed class LoopIterationObserver : IBusAccessObserver
    {
        // Value of each written address before the iteration's first write.
        private readonly Dictionary<uint, ushort> _originalValues = new();

        public bool FixedPoint { get; private set; }

        public void Start()
        {
            FixedPoint = true;
            _originalValues.Clear();
        }

        /// <summary>Whether every written address holds its starting value again.</summary>
        public bool RestoredMemory(ushort[] memory)
        {
            foreach ((uint address, ushort value) in _originalValues)
            {
                if (memory[address] != value)
                {
                    return false;
                }
            }
            return true;
        }

        public void ObserveWrite(uint address, ushort old, ushort value)
        {
            // RAM may change during the iteration (stack frames of calls) as
            // long as it ends unchanged; register writes have effects.
            if (address >= 0x7000 && !IsEffectFreeRegisterWrite(address))
            {
                FixedPoint = false;
                return;
            }
            _originalValues.TryAdd(address, old);
        }

        public void ObserveRegisterRead(uint address)
        {
            if (!IsEdgeStableRegister(address))
            {
                FixedPoint = false;
            }
        }
    }
}
