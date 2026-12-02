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
    private int _loopRepeats;
    private bool _loopRecording;
    private bool _loopStartDefersInterrupts;
    private ulong _loopStartEventTime;
    private long _loopCycles;
    private int _loopInstructions;
    private ulong _loopRomInstructions;

    /// <summary>Instructions accounted by fast-forward instead of executed, since reset.</summary>
    internal ulong SkippedLoopInstructions { get; private set; }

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
        if (_loopRecording)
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
            _loopRepeats = 0;
        }
        _loopRepeats++;
        if (_loopRepeats >= 2
            && (!_loopRetryAfter.TryGetValue(target, out ulong retry) || Instructions >= retry))
        {
            StartLoopRecording();
        }
    }

    private void StartLoopRecording()
    {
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
        _loopRecording = true;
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
        bool fixedPoint = _loopObserver.FixedPoint
            && _loopObserver.RestoredMemory(_memory)
            && Cpu.DefersInterruptSample == _loopStartDefersInterrupts
            && Cpu.State.Matches(_loopStartState);
        if (!fixedPoint)
        {
            _loopRetryAfter[_loopTarget] = Instructions + LoopRetryInterval;
            _loopRepeats = 0;
            return;
        }
        SkipLoopIterations();
    }

    /// <summary>Skip whole iterations that end at least one iteration before the next visible edge.</summary>
    private void SkipLoopIterations()
    {
        long untilEdge = (long)CpuCyclesUntil(_nextVisibleEventTime - Cycles) - _pendingCpuCycles;
        long iterations = (untilEdge - 1) / _loopCycles - 1;
        if (iterations <= 0)
        {
            return;
        }
        _pendingCpuCycles += iterations * _loopCycles;
        Instructions += (ulong)(iterations * _loopInstructions);
        SkippedLoopInstructions += (ulong)(iterations * _loopInstructions);
        RomInstructions += (ulong)iterations * _loopRomInstructions;
        // Skipped time may pass audio sample ticks, which nothing in the loop
        // observes; process them now in one batch.
        if (_pendingCpuCycles >= _cpuCycleBudget)
        {
            UpdateMachineTime();
        }
    }

    private void RejectLoop()
    {
        StopLoopRecording();
        _loopRetryAfter[_loopTarget] = Instructions + LoopRetryInterval;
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
        _loopRecording = false;
        Bus.AccessObserver = null;
        Cpu.DirectRamWrites = true;
    }

    /// <summary>
    /// Registers whose reads have no side effects and whose contents change
    /// only at peripheral edges or register writes.
    /// </summary>
    private static bool IsEdgeStableRegister(uint address)
    {
        int timer = TimerIndex(address);
        bool timerCounter = timer >= 0
            && address == (timer is 4 or 5 ? 0x7a2a + timer - 4 : TimerBase(timer) + 4);
        return !timerCounter
            && address != 0x70e0 // random number generator advances on read
            && address != 0x79b4 // microphone data read consumes a sample
            && address is not (>= 0x7b40 and <= 0x7b48) // SPI controller
            && address is not (>= 0x7b80 and <= 0x7fff); // sound processor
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
