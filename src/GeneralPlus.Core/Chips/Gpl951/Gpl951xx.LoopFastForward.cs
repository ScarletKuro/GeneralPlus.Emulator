// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Sound;

namespace GeneralPlus.Core.Chips.Gpl951;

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
/// Words the iteration writes before reading may end with other values: the
/// iteration run normally after every skip rewrites them before the edge.
/// </para>
/// <para>
/// Some firmware also toggles a GPIO output on every pass, a heartbeat on a
/// pin nothing modelled reads. Without a motion sensor on the GPIO pins, a
/// data write only sets the port's latch, so it has no effect beyond that
/// word. Such a latch, or a RAM word, that the iteration flips by an
/// exclusive-or with a constant is a toggle: the proof also covers it, and
/// an odd number of skipped iterations flips it once.
/// </para>
/// <para>
/// Audio sample ticks inside skipped time run afterwards as one batch. That
/// is exact only while the sound processor reads no word the iteration
/// changes, so its next such read is one more edge
/// (<see cref="ISoundProcessor.TicksSafeToBatch"/>). Sound drivers also poll
/// the channel status inside waits. It changes at sample ticks, but only
/// when a playing channel stops, which the sound processor bounds the same
/// way; an iteration reading it is accepted when the status is equal at both
/// ends.
/// </para>
/// </remarks>
public sealed partial class Gpl951xx
{
    // Longest iteration recorded, and how many instructions to wait before
    // re-checking a loop that was not a fixed point.
    private const int LoopIterationLimit = 4096;
    private const ulong LoopRetryInterval = 65536;
    // Most counter words an iteration may advance.
    private const int LoopCounterLimit = 4;
    // The sound channel status register, its offset in the control bank,
    // the flash bank register and master ticks per audio sample.
    private const uint SoundStatusRegister = 0x7b8f;
    private const uint SoundStatusOffset = SoundStatusRegister - 0x7b80;
    private const uint BankSwitchRegister = 0x7810;
    private const ulong SampleTicks = 1000;

    private readonly LoopIterationObserver _loopObserver = new(MemoryLayout.BootRomStart);
    private CpuState _loopStartState;
    private uint _loopTarget = uint.MaxValue;
    private int _loopRepeats;
    // The loop a skip last ran up to the next visible edge, and that edge:
    // no recording of the loop can lead to another skip before it.
    private uint _skippedLoop = uint.MaxValue;
    private ulong _skippedToEdge = ulong.MaxValue;
    private bool _loopStartDefersInterrupts;
    private ulong _loopStartEventTime;
    private long _loopCycles;
    private int _loopInstructions;
    private ulong _loopRomInstructions;
    // The recorded iteration's instructions, the address of the next one, and
    // the counters the last accepted iteration advances, with their steps.
    private readonly List<LoopInstruction> _loopTrace = new();
    private readonly List<(uint Address, ushort Step, bool Toggle)> _loopCounters = new();
    // Analysis state reused for every recorded iteration.
    private readonly List<(uint Address, ushort Start)> _loopChangedWords = new();
    private readonly List<(uint Address, ushort ToggleMask)> _loopCandidateWords = new();
    // GPIO data registers whose writes only set the latch after them: all of
    // them while no motion sensor uses the pins, none otherwise.
    // GPIO ports A-F: eight words each, the data register first, its output
    // latch after it and the key-change latch six words in.
    private static readonly LatchedPort[] GpioPorts =
    [
        GpioPort(0x7860), GpioPort(0x7868), GpioPort(0x7870), GpioPort(0x7878), GpioPort(0x7880), GpioPort(0x7888)
    ];
    private ReadOnlySpan<LatchedPort> LatchedGpioPorts => _motionBus is null ? GpioPorts : [];
    private readonly LoopValueFlow _loopValueFlow = new(MemoryLayout);
    private uint _loopNextAddress;
    private ushort _loopNextOpcode;
    // Reads an instruction's second word for the analysis, allocated once.
    private Func<uint, ushort>? _peekOperand;
    private int _loopFirstAccess;
    // Sound channel status when the recording started; sample memory reads
    // for the status bound, allocated once.
    private ushort _loopStartSoundStatus;
    private StableWordReader? _stableSampleReader;

    /// <summary>Instructions accounted by fast-forward instead of executed, since reset.</summary>
    public ulong SkippedLoopInstructions { get; private set; }

    private const ulong FingerprintStart = 14695981039346656037UL;
    private ulong _loopRecordings;
    private ulong _loopRecordedInstructions;
    private ulong _loopRecordingFingerprint = FingerprintStart;

    /// <summary>The recordings since reset and a fingerprint of the evidence they gave the analysis.</summary>
    public LoopRecordingStatistics LoopRecordings => new(_loopRecordings, _loopRecordedInstructions, _loopRecordingFingerprint);

    private void ResetLoopRecordingStatistics()
    {
        _loopRecordings = 0;
        _loopRecordedInstructions = 0;
        _loopRecordingFingerprint = FingerprintStart;
    }

    // Verdicts in the fingerprint.
    private const ulong RecordingStarted = 1;
    private const ulong EdgeInside = 2;
    private const ulong NotFixedPoint = 3;
    private const ulong StatusChanged = 4;
    private const ulong Accepted = 5;
    private const ulong Rejected = 6;
    private const ulong Cancelled = 7;

    private void Fingerprint(ulong value)
    {
        _loopRecordingFingerprint = (_loopRecordingFingerprint ^ value) * 1099511628211UL;
    }

    /// <summary>Account one executed instruction while an iteration is being recorded.</summary>
    private void RecordLoopInstruction(int cycles, int entry, ulong romInstruction)
    {
        int accesses = _loopObserver.Accesses.Count;
        _loopRecordedInstructions++;
        Fingerprint(((ulong)_loopNextAddress << 16) | _loopNextOpcode);
        Fingerprint((ulong)(cycles + entry));
        for (int access = _loopFirstAccess; access < accesses; access++)
        {
            LoopAccess recorded = _loopObserver.Accesses[access];
            Fingerprint(((ulong)recorded.Address << 1) | (recorded.Write ? 1UL : 0));
        }
        _loopTrace.Add(new LoopInstruction(_loopNextAddress, _loopNextOpcode, _loopFirstAccess, accesses - _loopFirstAccess));
        _loopFirstAccess = accesses;
        // The next opcode as it will be fetched: no bank switch or interrupt
        // comes between now and its execution while recording.
        _loopNextAddress = Cpu.ProgramCounter;
        _loopNextOpcode = Bus.Peek(_loopNextAddress);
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
            // A branch back to a loop already found not to repeat is an inner
            // loop of the iteration; the tests cover whatever the iteration
            // executed. Any other target is not a simple repetition: stopping
            // there keeps recordings short.
            if (target == _loopTarget)
            {
                CompleteLoopIteration();
            }
            else if (!Cpu.IsMutedLoop(target))
            {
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
        if (_loopRepeats < 2)
        {
            return;
        }
        if (RecordingCanSkip())
        {
            StartLoopRecording();
        }
        else
        {
            // Counted again from the edge: the first iteration after it
            // usually reacts to the edge and is no fixed point, and recording
            // it would mute the loop.
            _loopRepeats = 0;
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
        return _loopTarget != _skippedLoop || _skippedToEdge != _nextVisibleEventTime;
    }

    private void StartLoopRecording()
    {
        _loopRecordings++;
        Fingerprint(RecordingStarted);
        Fingerprint(_loopTarget);
        Cpu.WriteProgramCounterRegisters();
        _loopStartState = Cpu.State;
        _loopStartDefersInterrupts = Cpu.DefersInterruptSample;
        _loopStartEventTime = _nextVisibleEventTime;
        _loopStartSoundStatus = _sound.ReadControl(SoundStatusOffset);
        _loopCycles = 0;
        _loopInstructions = 0;
        _loopRomInstructions = 0;
        _loopTrace.Clear();
        _loopNextAddress = Cpu.ProgramCounter;
        _loopNextOpcode = Bus.Peek(_loopNextAddress);
        _loopFirstAccess = 0;
        _loopObserver.Start(_memory, _motionBus is null);
        Bus.AccessObserver = _loopObserver;
        // The observer must see RAM reads and writes, so they go through the bus.
        Cpu.DirectRamWrites = false;
        Cpu.SuspendDirectRamReads();
        Cpu.ObserveEveryInstruction = true;
    }

    private void CompleteLoopIteration()
    {
        StopLoopRecording();
        if (_nextVisibleEventTime != _loopStartEventTime)
        {
            // An edge fell inside the iteration, which may have read values
            // from both sides of it. Inconclusive: record the next iteration.
            Fingerprint(EdgeInside);
            return;
        }
        Cpu.WriteProgramCounterRegisters();
        bool repeats = _loopObserver.FixedPoint
            && Cpu.DefersInterruptSample == _loopStartDefersInterrupts
            && Cpu.State.Matches(_loopStartState);
        _loopCounters.Clear();
        if (!repeats || (!_loopObserver.RestoredMemory(_memory) && !FindLoopCounters()))
        {
            Fingerprint(NotFixedPoint);
            PostponeLoop();
            return;
        }
        bool readsStatus = _loopObserver.ReadsSoundStatus;
        if (readsStatus && _sound.ReadControl(SoundStatusOffset) != _loopStartSoundStatus)
        {
            // A channel stopped during the iteration. Inconclusive.
            Fingerprint(StatusChanged);
            return;
        }
        Cpu.AcceptLoop(_loopTarget);
        // Read before the skip: processing the skipped time can move it to the next edge.
        ulong visibleEdge = _nextVisibleEventTime;
        ulong soundEdge = SoundBatchEdge(readsStatus);
        SkipLoopIterations(Math.Min(visibleEdge, soundEdge));
        Fingerprint(Accepted);
        Fingerprint(SkippedLoopInstructions);
        if (soundEdge >= visibleEdge)
        {
            _skippedLoop = _loopTarget;
            _skippedToEdge = visibleEdge;
        }
    }

    /// <summary>
    /// Machine time of the first sample tick that skipped time cannot defer:
    /// one that may read a word the iteration changes or, if the iteration
    /// reads the channel status, may change that status.
    /// </summary>
    /// <remarks>
    /// Skipped sample ticks run afterwards in one batch, when RAM holds the
    /// values of the last iteration (counters advanced, temporary stack words
    /// restored). Stepping would have run each tick among the iterations, so
    /// a tick reading such a word could see another value. Channels only clear
    /// status bits on their own, so a status equal at both ends of the
    /// iteration held throughout it.
    /// </remarks>
    private ulong SoundBatchEdge(bool readsStatus)
    {
        if (_nextVisibleEventTime <= _nextSample)
        {
            return _nextSample;
        }
        ulong span = (_nextVisibleEventTime - _nextSample) / SampleTicks + 1;
        _stableSampleReader ??= ReadStableSampleWord;
        int ticks = _sound.TicksSafeToBatch((int)Math.Min(span, int.MaxValue), readsStatus, _stableSampleReader);
        return _nextSample + (ulong)ticks * SampleTicks;
    }

    /// <summary>
    /// Memory words the recorded iteration cannot change: flash, unless it
    /// is banked and the iteration switches banks, and RAM it never writes.
    /// </summary>
    private bool ReadStableSampleWord(uint address, out ushort value)
    {
        address &= MemoryBus.AddressMask;
        value = 0;
        if (address >= 0x9000)
        {
            if (address >= 0x200000 && _loopObserver.ChangesBank)
            {
                return false;
            }
            value = Bus.ReadDevice(address);
            return true;
        }
        if (address < 0x7000 && !_loopObserver.Wrote(address))
        {
            value = _memory[address];
            return true;
        }
        return false;
    }

    private static LatchedPort GpioPort(uint data)
    {
        return new LatchedPort(data, data + 1, data + 6);
    }

    private static bool IsPortData(ReadOnlySpan<LatchedPort> ports, uint address)
    {
        foreach (LatchedPort port in ports)
        {
            if (port.Data == address)
            {
                return true;
            }
        }
        return false;
    }

    private static bool IsPortLatch(ReadOnlySpan<LatchedPort> ports, uint address)
    {
        foreach (LatchedPort port in ports)
        {
            if (port.Latch == address)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Accept an iteration that left RAM words or GPIO latches changed when it
    /// provably only counts or toggles in them, recording each word and its
    /// step for the skip.
    /// </summary>
    private bool FindLoopCounters()
    {
        ReadOnlySpan<LoopAccess> accesses = CollectionsMarshal.AsSpan(_loopObserver.Accesses);
        ReadOnlySpan<LatchedPort> latched = LatchedGpioPorts;
        _loopObserver.FindChangedWords(_memory, _loopChangedWords);
        _loopValueFlow.FindFirstAccesses(accesses, latched);
        _loopCandidateWords.Clear();
        foreach ((uint address, ushort start) in CollectionsMarshal.AsSpan(_loopChangedWords))
        {
            // Words the iteration writes before reading are rewritten by the
            // next one; a latched data word is never read back (reads return
            // the latch) and is rewritten the same way.
            if (_loopValueFlow.WrittenBeforeRead(address) || IsPortData(latched, address))
            {
                continue;
            }
            if (_loopCandidateWords.Count == LoopCounterLimit || (address >= MemoryLayout.RamEnd && !IsPortLatch(latched, address)))
            {
                return false;
            }
            _loopCandidateWords.Add((address, (ushort)(start ^ _memory[address])));
        }
        // Immediates are read when needed. After a bank switch the bank in
        // place need not be the one an instruction ran from: none are known.
        _peekOperand ??= address => Bus.Peek(address);
        Func<uint, ushort>? operands = _loopObserver.ChangesBank ? null : _peekOperand;
        if (!_loopValueFlow.Proves(CollectionsMarshal.AsSpan(_loopTrace), accesses, CollectionsMarshal.AsSpan(_loopCandidateWords), latched, operands))
        {
            return false;
        }
        foreach ((uint address, ushort start) in CollectionsMarshal.AsSpan(_loopChangedWords))
        {
            foreach ((uint candidate, ushort toggleMask) in CollectionsMarshal.AsSpan(_loopCandidateWords))
            {
                if (candidate == address)
                {
                    bool toggle = _loopValueFlow.Toggled(address);
                    _loopCounters.Add((address, toggle ? toggleMask : (ushort)(_memory[address] - start), toggle));
                }
            }
        }
        return true;
    }

    /// <summary>Skip whole iterations that end at least one iteration before <paramref name="edge"/>.</summary>
    private void SkipLoopIterations(ulong edge)
    {
        if (edge <= Cycles)
        {
            return;
        }
        long untilEdge = (long)CpuCyclesUntil(edge - Cycles) - Cpu.PendingCycles;
        long iterations = (untilEdge - 1) / _loopCycles - 1;
        if (iterations <= 0)
        {
            return;
        }
        Cpu.PendingCycles += iterations * _loopCycles;
        Instructions += (ulong)(iterations * _loopInstructions);
        SkippedLoopInstructions += (ulong)(iterations * _loopInstructions);
        RomInstructions += (ulong)iterations * _loopRomInstructions;
        foreach ((uint address, ushort step, bool toggle) in _loopCounters)
        {
            _memory[address] = toggle
                ? (ushort)(_memory[address] ^ ((iterations & 1) != 0 ? step : 0))
                : (ushort)(_memory[address] + (ushort)((ulong)iterations * step));
        }
        // Skipped time may pass audio sample ticks, which nothing in the loop
        // observes; process them now in one batch.
        if (Cpu.PendingCycles >= Cpu.EventCycleBudget)
        {
            UpdateMachineTime();
        }
    }

    private void RejectLoop()
    {
        Fingerprint(Rejected);
        StopLoopRecording();
        PostponeLoop();
    }

    /// <summary>The current loop is not a fixed point: check it again after the retry interval.</summary>
    private void PostponeLoop()
    {
        // The CPU stops reporting its backward branches until then.
        Cpu.MuteLoop(_loopTarget, LoopRetryInterval);
        _loopRepeats = 0;
    }

    /// <summary>Abandon a recording without judging the loop (reset, restore, idle, clock change).</summary>
    private void CancelLoopRecording()
    {
        if (Cpu.ObserveEveryInstruction)
        {
            Fingerprint(Cancelled);
        }
        StopLoopRecording();
        _loopRepeats = 0;
    }

    private void StopLoopRecording()
    {
        Cpu.ObserveEveryInstruction = false;
        Bus.AccessObserver = null;
        Cpu.DirectRamWrites = true;
        Cpu.ResumeDirectRamReads();
    }

    /// <summary>
    /// Registers whose writes, in this model, only store the value. The
    /// watchdog is not emulated, so clearing it has no effect; modelling it
    /// must remove it from this set. The bank switch only selects the flash
    /// bank later reads use, so an iteration that ends with it unchanged and
    /// writes it the same value every time repeats.
    /// </summary>
    private static bool IsEffectFreeRegisterWrite(uint address)
    {
        return address is 0x780b // P_WatchDog_Clear
            or 0x7810; // P_BankSwitch
    }

    /// <summary>Checks the bus effects of one recorded iteration.</summary>
    private sealed class LoopIterationObserver : IBusAccessObserver
    {
        // Value of each written address before the iteration's first write.
        private readonly LoopAddressMap<ushort> _originalValues;
        private ushort[] _memory = [];
        // Whether GPIO data writes only set the latch (no motion sensor).
        private bool _gpioLatchesOnly;

        public bool FixedPoint { get; private set; }

        /// <summary>Whether the iteration read the sound channel status.</summary>
        public bool ReadsSoundStatus { get; private set; }

        /// <summary>Whether the iteration wrote a different flash bank, even if it restored it.</summary>
        public bool ChangesBank { get; private set; }

        /// <summary>The data accesses of the iteration, in order.</summary>
        public List<LoopAccess> Accesses { get; } = new();

        /// <param name="dataEnd">One past the highest data address an iteration can write: the boot ROM's start.</param>
        public LoopIterationObserver(uint dataEnd)
        {
            _originalValues = new(dataEnd);
        }

        public void Start(ushort[] memory, bool gpioLatchesOnly)
        {
            _memory = memory;
            _gpioLatchesOnly = gpioLatchesOnly;
            FixedPoint = true;
            ReadsSoundStatus = false;
            ChangesBank = false;
            _originalValues.Clear();
            Accesses.Clear();
        }

        /// <summary>Fills <paramref name="changed"/> with the written addresses that no longer hold their starting value, with that value.</summary>
        public void FindChangedWords(ushort[] memory, List<(uint Address, ushort Start)> changed)
        {
            changed.Clear();
            foreach (uint address in _originalValues.Addresses)
            {
                _originalValues.TryGetValue(address, out ushort value);
                if (memory[address] != value)
                {
                    changed.Add((address, value));
                }
            }
        }

        /// <summary>Whether the iteration wrote the address at any point.</summary>
        public bool Wrote(uint address)
        {
            return _originalValues.ContainsKey(address);
        }

        /// <summary>Whether every written address holds its starting value again.</summary>
        public bool RestoredMemory(ushort[] memory)
        {
            foreach (uint address in _originalValues.Addresses)
            {
                _originalValues.TryGetValue(address, out ushort value);
                if (memory[address] != value)
                {
                    return false;
                }
            }
            return true;
        }

        public void ObserveWrite(uint address, ushort old, ushort value)
        {
            Accesses.Add(new LoopAccess(address, Write: true));
            if (address == BankSwitchRegister && value != old)
            {
                ChangesBank = true;
            }
            // RAM may change during the iteration (stack frames of calls) as
            // long as it ends unchanged; register writes have effects, but a
            // GPIO data or buffer write without a motion sensor only sets the
            // latch, which a data write also stores.
            bool gpio = _gpioLatchesOnly && address is >= 0x7860 and < 0x7890 && (address & 7) is 0 or 1;
            if (address >= 0x7000 && !IsEffectFreeRegisterWrite(address) && !gpio)
            {
                FixedPoint = false;
                return;
            }
            _originalValues.TryAdd(address, old);
            if (gpio && (address & 7) == 0)
            {
                _originalValues.TryAdd(address + 1, _memory[address + 1]);
            }
        }

        public void ObserveRegisterRead(uint address)
        {
            Accesses.Add(new LoopAccess(address, Write: false));
            if (address == SoundStatusRegister)
            {
                // Bounded separately: see SoundStatusEdge.
                ReadsSoundStatus = true;
            }
            else if (!IsEdgeStableRegister(address))
            {
                FixedPoint = false;
            }
        }

        public void ObserveRamRead(uint address)
        {
            Accesses.Add(new LoopAccess(address, Write: false));
        }
    }
}
