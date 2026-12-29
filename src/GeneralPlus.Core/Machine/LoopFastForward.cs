// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Core.Machine;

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
/// When a backward branch (a relative jump, or a far goto) repeatedly returns
/// to the same address, one full iteration is recorded; inner loops already
/// found not to repeat are part of it, while a branch back to any other
/// target ends the recording. It is a fixed point if it ends in exactly the CPU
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
/// <para>
/// Many waits also count their iterations in RAM. An iteration that meets
/// every condition except that it leaves a few RAM words changed is accepted
/// when <see cref="LoopValueFlow"/> proves from its recorded instructions and
/// accesses that it only adds a constant to each of those words, and that
/// their values decide nothing else. The skipped iterations then advance each
/// counter by that constant per iteration, modulo 65536.
/// Words, registers and flags the iteration writes before reading may end with
/// other values: the iteration run normally after every skip rewrites them
/// before the edge.
/// </para>
/// <para>
/// A delay loop also compares its counter with a limit. Such an iteration
/// repeats only until the comparison comes out differently, so the skip then
/// stops one iteration short of that too, and the loop ends by itself. The same
/// holds for a delay that touches no memory and counts a register down
/// (<see cref="LoopRegisterCountdown"/>).
/// </para>
/// <para>
/// A wait can also read a hardware clock until it has run for long enough.
/// <see cref="LoopReplay"/> then repeats the iteration by computing only what the
/// clock's count changes in it, up to the edge or until the loop would end.
/// </para>
/// <para>
/// The chip decides everything about its hardware by deriving from this class:
/// when the next edge is, which register accesses an iteration may repeat, which
/// ports only latch what is written to them, and how far time may be skipped. A
/// chip that overrides nothing optional has only loops free of register accesses
/// skipped.
/// </para>
/// </remarks>
internal abstract partial class LoopFastForward : IBusAccessObserver
{
    // Longest iteration recorded, and how many instructions to wait before
    // re-checking a loop that was not a fixed point.
    private const int IterationLimit = 4096;
    private const ulong RetryInterval = 65536;

    private readonly UnspCpu _cpu;
    private readonly ushort[] _memory;
    private CpuState _startState;
    private uint _target = uint.MaxValue;
    private int _repeats;
    // The loop a skip last ran up to the next visible edge, and that edge:
    // no recording of the loop can lead to another skip before it.
    private uint _skippedLoop = uint.MaxValue;
    private ulong _skippedToEdge = ulong.MaxValue;
    private bool _startDefersInterrupts;
    private ulong _startEventTime;
    private long _iterationCycles;
    private int _iterationInstructions;
    private ulong _iterationRomInstructions;
    // The recorded iteration's instructions and the address of the next one.
    private readonly List<LoopInstruction> _trace = new();
    private uint _nextAddress;
    private ushort _nextOpcode;
    private int _firstAccess;

    /// <param name="cpu">The CPU whose loops are skipped.</param>
    /// <param name="memory">The chip's memory by word address, including the words behind its registers.</param>
    /// <param name="dataEnd">One past the highest data address an iteration can write.</param>
    /// <param name="valueFlow">Proves that changed words only count or toggle.</param>
    protected LoopFastForward(UnspCpu cpu, ushort[] memory, uint dataEnd, LoopValueFlow valueFlow)
    {
        _cpu = cpu;
        _memory = memory;
        _originalValues = new(dataEnd);
        _valueFlow = valueFlow;
        _replay = new LoopReplay(RegisterMap.First, dataEnd);
        _peekOperand = Peek;
        _startWord = StartWord;
        _endWord = EndWord;
    }

    /// <summary>Machine time of the next edge whose effects the CPU can observe.</summary>
    protected abstract ulong NextVisibleEdge { get; }

    /// <summary>Reads a word as an instruction fetch would, without side effects.</summary>
    protected abstract ushort Peek(uint address);

    /// <summary>
    /// Sends the CPU's data accesses to <paramref name="observer"/>, or stops
    /// doing so when it is null. Memory accesses must then use the bus.
    /// </summary>
    protected abstract void Observe(IBusAccessObserver? observer);

    /// <summary>
    /// CPU cycles after those already executed that the recorded iteration may
    /// be repeated for, or 0 for none.
    /// </summary>
    /// <param name="reachesVisibleEdge">Whether that is as far as the next visible edge.</param>
    protected abstract long CyclesUntilLimit(out bool reachesVisibleEdge);

    /// <summary>Whether recording a loop at this address can prove anything; if not, it only slows the loop down.</summary>
    protected virtual bool CanRecord(uint target) => true;

    /// <summary>A recording starts: forget what the last one accessed.</summary>
    protected virtual void OnRecordingStarted()
    {
    }

    /// <summary>
    /// Whether an iteration that repeats itself proves the next ones will;
    /// otherwise the loop is simply recorded again.
    /// </summary>
    protected virtual bool IsConclusive() => true;

    /// <summary>Skipped cycles were added to the CPU's pending ones.</summary>
    protected virtual void OnSkipped()
    {
    }

    /// <summary>The CPU executed an instruction it reports: one being recorded, or a taken backward branch.</summary>
    public void OnInstruction(int cycles, int entryCycles, ulong romInstruction)
    {
        if (_cpu.ObserveEveryInstruction)
        {
            RecordInstruction(cycles, entryCycles, romInstruction);
        }
        if (_cpu.BackwardBranchTaken && entryCycles == 0)
        {
            OnBackwardBranch();
        }
    }

    /// <summary>Forget every loop and the statistics (machine reset).</summary>
    public void Reset()
    {
        Cancel();
        _cpu.UnmuteLoops();
        _target = uint.MaxValue;
        _comparingLoop = uint.MaxValue;
        _clockLoop = uint.MaxValue;
        _shortSkips = 0;
        _skippedLoop = uint.MaxValue;
        _skippedToEdge = ulong.MaxValue;
        ResetStatistics();
    }

    /// <summary>Account one executed instruction while an iteration is being recorded.</summary>
    private void RecordInstruction(int cycles, int entry, ulong romInstruction)
    {
        int accesses = _accesses.Count;
        _recordedInstructions++;
        Fingerprint(((ulong)_nextAddress << 16) | _nextOpcode);
        Fingerprint((ulong)(cycles + entry));
        for (int access = _firstAccess; access < accesses; access++)
        {
            LoopAccess recorded = _accesses[access];
            Fingerprint(((ulong)recorded.Address << 1) | (recorded.Write ? 1UL : 0));
        }
        if (_keepsComparisons && _nextOpcode >> 12 == CompareGroup)
        {
            NoteComparison();
        }
        _trace.Add(new LoopInstruction(_nextAddress, _nextOpcode, _firstAccess, accesses - _firstAccess));
        if (_keepsSnapshots)
        {
            NoteSnapshot();
        }
        _firstAccess = accesses;
        NoteNextInstruction();
        _iterationCycles += cycles + entry;
        _iterationInstructions++;
        _iterationRomInstructions += romInstruction;
        if (entry != 0)
        {
            // An interrupt says nothing about the loop itself; look again later.
            Cancel();
        }
        else if (_iterationInstructions > IterationLimit)
        {
            RejectLoop();
        }
    }

    /// <summary>Keep the next instruction's address and opcode for when it has executed.</summary>
    /// <remarks>
    /// The opcode is as it will be fetched: no bank switch or interrupt comes
    /// between now and its execution while recording. This runs for every
    /// recorded instruction, so code in flash avoids the call into the chip.
    /// </remarks>
    private void NoteNextInstruction()
    {
        _nextAddress = _cpu.ProgramCounter;
        if (!_cpu.TryPeekFlash(_nextAddress, out _nextOpcode))
        {
            _nextOpcode = Peek(_nextAddress);
        }
    }

    /// <summary>A taken backward branch ends an iteration of a candidate loop.</summary>
    private void OnBackwardBranch()
    {
        uint target = _cpu.ProgramCounter;
        if (_cpu.ObserveEveryInstruction)
        {
            // A branch back to a loop already found not to repeat is an inner
            // loop of the iteration; the tests cover whatever the iteration
            // executed. Any other target is not a simple repetition: stopping
            // there keeps recordings short.
            if (target == _target)
            {
                CompleteIteration();
            }
            else if (!_cpu.IsMutedLoop(target))
            {
                RejectLoop();
            }
            return;
        }
        if (target != _target)
        {
            _target = target;
            _repeats = 0;
        }
        _repeats++;
        if (_repeats < 2)
        {
            return;
        }
        if (!CanRecord(target))
        {
            PostponeLoop();
            return;
        }
        if (RecordingCanSkip())
        {
            StartRecording();
        }
        else
        {
            // Counted again from the edge: the first iteration after it
            // usually reacts to the edge and is no fixed point, and recording
            // it would mute the loop.
            _repeats = 0;
        }
    }

    /// <summary>
    /// Whether recording an iteration of the current loop can lead to a skip.
    /// A skip of the loop that ran up to the next visible edge stops one or
    /// two iterations short of it, so a recording started after it either
    /// has the edge fall inside it or leaves nothing to skip: both cost a
    /// slowly executed iteration for nothing. The loop then runs normally past
    /// the edge and is recorded after it.
    /// </summary>
    private bool RecordingCanSkip()
    {
        return _target != _skippedLoop || _skippedToEdge != NextVisibleEdge;
    }

    private void StartRecording()
    {
        _recordings++;
        Fingerprint(RecordingStarted);
        Fingerprint(_target);
        _cpu.WriteProgramCounterRegisters();
        _startState = _cpu.State;
        _startDefersInterrupts = _cpu.DefersInterruptSample;
        _startEventTime = NextVisibleEdge;
        _iterationCycles = 0;
        _iterationInstructions = 0;
        _iterationRomInstructions = 0;
        _trace.Clear();
        _comparisons.Clear();
        _keepsComparisons = _target == _comparingLoop;
        StartClockRecording();
        NoteNextInstruction();
        _firstAccess = 0;
        ClearAccesses();
        OnRecordingStarted();
        Observe(this);
        _cpu.ObserveEveryInstruction = true;
    }

    private void CompleteIteration()
    {
        StopRecording();
        if (NextVisibleEdge != _startEventTime)
        {
            // An edge fell inside the iteration, which may have read values
            // from both sides of it. Inconclusive: record the next iteration.
            Fingerprint(EdgeInside);
            return;
        }
        _cpu.WriteProgramCounterRegisters();
        _counters.Clear();
        _countdown = null;
        _iterationLimit = long.MaxValue;
        _missesComparison = false;
        if (_clockReads.Count != 0)
        {
            CompleteClockIteration();
            return;
        }
        if (!IterationRepeats())
        {
            if (_missesComparison && !_keepsComparisons)
            {
                // Perhaps a delay loop: record the next iteration with its compares.
                Fingerprint(Inconclusive);
                _comparingLoop = _target;
                return;
            }
            Fingerprint(NotFixedPoint);
            PostponeLoop();
            return;
        }
        if (!IsConclusive())
        {
            Fingerprint(Inconclusive);
            return;
        }
        // One iteration must still run normally before the one that ends the loop.
        long countable = _iterationLimit - 1;
        if (countable <= 0)
        {
            // About to end: so short a loop is not worth recording each time.
            Fingerprint(NotFixedPoint);
            PostponeLoop();
            return;
        }
        _cpu.AcceptLoop(_target);
        // Read before the skip: processing the skipped time can move it to the next edge.
        ulong visibleEdge = NextVisibleEdge;
        // Whole iterations that end at least one iteration before the limit.
        long iterations = ((CyclesUntilLimit(out bool reachesVisibleEdge) - 1) / _iterationCycles) - 1;
        bool endsByItself = countable < iterations;
        SkipIterations(Math.Min(iterations, countable));
        FinishSkip(endsByItself, reachesVisibleEdge, visibleEdge);
    }

    /// <summary>Note where a skip of the current loop led.</summary>
    /// <param name="endsByItself">Whether the loop ends before the edge.</param>
    /// <param name="reachesVisibleEdge">Whether it was limited by that edge alone.</param>
    /// <param name="visibleEdge">The next visible edge before the skip.</param>
    private void FinishSkip(bool endsByItself, bool reachesVisibleEdge, ulong visibleEdge)
    {
        Fingerprint(Accepted);
        Fingerprint(SkippedInstructions);
        if (endsByItself)
        {
            // Do not record the last iteration: it would only find the loop ending.
            _repeats = 0;
        }
        else if (reachesVisibleEdge)
        {
            _skippedLoop = _target;
            _skippedToEdge = visibleEdge;
        }
    }

    /// <summary>
    /// Whether every iteration that starts as this one ended repeats it, up to
    /// the counters it advances and for <see cref="_iterationLimit"/> iterations.
    /// </summary>
    private bool IterationRepeats()
    {
        if (!_fixedPoint || _cpu.DefersInterruptSample != _startDefersInterrupts)
        {
            return false;
        }
        bool sameState = _cpu.State.Matches(_startState);
        if (sameState && MemoryRestored())
        {
            return true;
        }
        return sameState
            ? FindCounterCandidates() && FindCounters()
            : _cpu.State.MatchesExceptValues(_startState)
                && (FindRegisterCountdown() || (FindFewCounterCandidates() && FindCounters()));
    }

    private void SkipIterations(long iterations)
    {
        if (iterations <= 0)
        {
            return;
        }
        ulong instructions = (ulong)(iterations * _iterationInstructions);
        _cpu.PendingCycles += iterations * _iterationCycles;
        _cpu.InstructionCount += instructions;
        SkippedInstructions += instructions;
        _cpu.RomInstructionCount += (ulong)iterations * _iterationRomInstructions;
        AdvanceCounters(iterations);
        OnSkipped();
    }

    private void RejectLoop()
    {
        Fingerprint(Rejected);
        StopRecording();
        PostponeLoop();
    }

    /// <summary>The current loop is not a fixed point: check it again after the retry interval.</summary>
    private void PostponeLoop()
    {
        // The CPU stops reporting its backward branches until then.
        _cpu.MuteLoop(_target, RetryInterval);
        _repeats = 0;
    }

    /// <summary>Abandon a recording without judging the loop (reset, restore, idle, clock change).</summary>
    public void Cancel()
    {
        if (_cpu.ObserveEveryInstruction)
        {
            Fingerprint(Cancelled);
        }
        StopRecording();
        _repeats = 0;
    }

    private void StopRecording()
    {
        _cpu.ObserveEveryInstruction = false;
        Observe(null);
    }
}
