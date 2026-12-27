// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices;
using GeneralPlus.Diagnostics.Code;
using GeneralPlus.Diagnostics.Disassembly;
using GeneralPlus.Diagnostics.Scenarios;
using GeneralPlus.Diagnostics.Traces;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>A bounded, persistent guest debugger. Every step uses the machine scheduler.</summary>
/// <param name="machine">The machine to step and inspect.</param>
/// <param name="inputs">The board wiring its inputs drive.</param>
public sealed partial class DebugSession(IMachine machine, DeviceInputs inputs)
{
    /// <summary>A session whose inputs start released.</summary>
    public DebugSession(IMachine machine, HandheldControls controls)
        : this(machine, new DeviceInputs(machine, controls))
    {
    }

    /// <summary>The machine the session steps.</summary>
    public IMachine Machine { get; } = machine;

    /// <summary>Device inputs applied between steps and by played scenarios.</summary>
    public DeviceInputs Inputs { get; } = inputs;

    /// <summary>Word addresses that stop a run before the instruction there executes.</summary>
    public HashSet<uint> Breakpoints { get; } = [];

    /// <summary>Memory ranges whose CPU or DMA accesses stop a run after the instruction that made or started them.</summary>
    public List<MemoryWatchpoint> Watchpoints { get; } = [];

    /// <summary>CPU interrupt lines (see <see cref="InterruptLine"/>) that stop a run before their handler's first instruction.</summary>
    public HashSet<int> Interrupts { get; } = [];

    /// <summary>Collects the code that runs; null when nothing is recorded, so that frames run at full speed.</summary>
    public CodeRecorder? Recorder { get; set; }

    // Calls in progress, innermost on top: each call's return address and
    // the stack pointer just after it pushed its return frame.
    private readonly Stack<(uint ReturnAddress, uint StackPointer)> _calls = new();
    // Addresses of the last instructions stepped, oldest overwritten first;
    // decoded only at a stop, since decoding every step dominates its cost.
    private readonly uint[] _recent = new uint[16];
    private long _recentCount;
    // Entries a profile lists per table.
    private const int ProfileEntries = 16;
    private bool _faulted;

    /// <summary>Runs up to <paramref name="maximumSteps"/> scheduler steps, stopping at a breakpoint or watchpoint.</summary>
    public DebugStop Run(int maximumSteps, bool stopAtBreakpoints = true)
    {
        if (maximumSteps is < 1 or > 10000000)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumSteps), "Use 1 through 10000000 scheduler steps per command.");
        }
        return RunCore(maximumSteps, stopAtBreakpoints, ulong.MaxValue);
    }

    /// <summary>Runs to the frame boundary <paramref name="frames"/> frames ahead, unless a breakpoint or watchpoint stops it first.</summary>
    /// <remarks>
    /// With nothing to stop at, frames run at full speed instead of being
    /// stepped; the calls and instructions they made are then unknown, so the
    /// call stack and history start afresh.
    /// </remarks>
    public DebugStop RunFrames(int frames, bool stopAtBreakpoints = true)
    {
        if (frames is < 1 or > 1000)
        {
            throw new ArgumentOutOfRangeException(nameof(frames), "Use 1 through 1000 frames per command.");
        }
        ulong target = Machine.Frames + (ulong)frames;
        if (Recorder is not null || Watchpoints.Count > 0 || Interrupts.Count > 0 || (stopAtBreakpoints && Breakpoints.Count > 0))
        {
            return RunCore(long.MaxValue, stopAtBreakpoints, target);
        }
        EnsureRunnable();
        try
        {
            while (Machine.Frames < target)
            {
                Machine.RunFrame();
            }
        }
        catch
        {
            _faulted = true;
            throw;
        }
        _calls.Clear();
        _recentCount = 0;
        return new("frames", 0, Machine.Cpu.ProgramCounter, Machine.Instructions, Machine.Cycles, Machine.Frames, null, [], []);
    }

    /// <summary>
    /// Plays a scenario's inputs from the current state, frame by frame as
    /// <see cref="RunFrames"/> runs them, until it ends or a breakpoint or
    /// watchpoint stops it. Its initial save, profile and assertions are not used.
    /// </summary>
    public DebugPlayed Play(ReplayScenario scenario)
    {
        var playback = new ScenarioPlayback(scenario, Inputs);
        long steps = 0;
        DebugStop? stop = null;
        for (int frame = 0; frame < scenario.Frames; frame++)
        {
            playback.BeforeFrame(frame);
            stop = RunFrames(1);
            steps += stop.Steps;
            if (stop.Reason != "frames")
            {
                return new DebugPlayed(frame, scenario.Frames, stop with { Steps = steps });
            }
        }
        stop ??= new("frames", 0, Machine.Cpu.ProgramCounter, Machine.Instructions, Machine.Cycles, Machine.Frames, null, [], CallStack());
        return new DebugPlayed(scenario.Frames, scenario.Frames, stop with { Steps = steps });
    }

    /// <summary>
    /// Runs until the watchpoints have been hit <paramref name="count"/> times,
    /// recording each hit with its frame and call stack; a breakpoint, an interrupt or
    /// <paramref name="maximumSteps"/> ends it early.
    /// </summary>
    public DebugHits CollectHits(int count, long maximumSteps)
    {
        if (Watchpoints.Count == 0)
        {
            throw new InvalidOperationException("Collecting hits needs a watchpoint.");
        }
        if (count is < 1 or > 10000 || maximumSteps is < 1 or > 1000000000)
        {
            throw new ArgumentOutOfRangeException(nameof(count), "Use 1 through 10000 hits within 1 through 1000000000 steps.");
        }
        var hits = new List<DebugHit>();
        long steps = 0;
        string reason = "limit";
        while (hits.Count < count && steps < maximumSteps)
        {
            DebugStop stop = RunCore(maximumSteps - steps, stopAtBreakpoints: true, ulong.MaxValue);
            steps += stop.Steps;
            if (stop.Access is { } access)
            {
                hits.Add(new DebugHit(stop.Frame, access, stop.CallStack));
            }
            if (stop.Interrupt is not null || stop.Access is null)
            {
                reason = stop.Interrupt is null ? stop.Reason : "interrupt";
                break;
            }
        }
        return new DebugHits(hits.Count == count ? "count" : reason, steps, hits.ToArray());
    }

    /// <summary>
    /// Steps <paramref name="frames"/> frames, unless a breakpoint or watchpoint
    /// stops it first, counting the instructions executed at each address and
    /// the CPU's reads and writes of each hardware register.
    /// </summary>
    /// <remarks>
    /// Stepping executes every instruction, so loops that fast-forward when
    /// running count in full: the profile shows the work the guest does, not
    /// what emulating it costs.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="frames"/> is not 1 through 600.</exception>
    public DebugProfile Profile(int frames)
    {
        if (frames is < 1 or > 600)
        {
            throw new ArgumentOutOfRangeException(nameof(frames), "Profile 1 through 600 frames.");
        }
        var instructions = new Dictionary<uint, long>();
        var registers = new Dictionary<(uint Address, bool Write), long>();
        ulong startFrame = Machine.Frames;
        DebugStop stop = RunCore(long.MaxValue, stopAtBreakpoints: true, startFrame + (ulong)frames,
            beforeInstruction: pc => instructions[pc] = instructions.GetValueOrDefault(pc) + 1,
            onAccess: (address, _, write) =>
            {
                if (address is >= RegisterMap.First and <= RegisterMap.Last)
                {
                    registers[(address, write)] = registers.GetValueOrDefault((address, write)) + 1;
                }
            });
        DebugCount[] regions = instructions
            .GroupBy(pair => pair.Key & ~0x3fu, pair => pair.Value)
            .Select(region => new DebugCount(region.Key, region.Sum()))
            .OrderByDescending(region => region.Count)
            .Take(ProfileEntries)
            .ToArray();
        DebugCount[] addresses = instructions
            .OrderByDescending(pair => pair.Value)
            .Take(ProfileEntries)
            .Select(pair => new DebugCount(pair.Key, pair.Value))
            .ToArray();
        DebugAccessCount[] accesses = registers
            .OrderByDescending(pair => pair.Value)
            .Take(ProfileEntries)
            .Select(pair => new DebugAccessCount(pair.Key.Address, pair.Key.Write, pair.Value))
            .ToArray();
        return new DebugProfile(stop, stop.Frame - startFrame, instructions.Values.Sum(), regions, addresses, accesses);
    }

    /// <summary>
    /// Steps up to <paramref name="steps"/> scheduler steps, unless a breakpoint
    /// or watchpoint stops it first, recording each instruction executed and
    /// the data accesses it made.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="steps"/> is not 1 through 10000.</exception>
    public DebugTrace Trace(int steps)
    {
        if (steps is < 1 or > 10000)
        {
            throw new ArgumentOutOfRangeException(nameof(steps), "Trace 1 through 10000 steps.");
        }
        var traced = new List<DebugTraceStep>();
        DisassembledInstruction? current = null;
        var accesses = new List<HardwareEvent>();
        void Finish()
        {
            if (current is not null)
            {
                traced.Add(new DebugTraceStep(current, accesses.ToArray()));
                accesses.Clear();
            }
        }
        DebugStop stop = RunCore(steps, stopAtBreakpoints: true, ulong.MaxValue,
            beforeInstruction: pc =>
            {
                Finish();
                current = Disassemble(pc, 1)[0];
            },
            onAccess: (address, value, write) =>
            {
                // The instruction's own words are fetches, not data accesses.
                bool fetch = !write && current is not null
                    && address - current.Address < (uint)current.Words.Length;
                if (current is not null && !fetch)
                {
                    accesses.Add(new HardwareEvent(Machine.Cycles, current.Address, address, value, write));
                }
            });
        Finish();
        return new DebugTrace(stop, traced.ToArray());
    }

    /// <param name="maximumSteps">Scheduler steps to run at most.</param>
    /// <param name="stopAtBreakpoints">Whether breakpoints stop the run; watchpoints and interrupts always do.</param>
    /// <param name="frameTarget">Frame count at which the run stops.</param>
    /// <param name="beforeInstruction">Called with the PC before each instruction the CPU executes; idle steps call nothing.</param>
    /// <param name="onAccess">Called with every CPU access, instruction fetches included: address, value, write.</param>
    private DebugStop RunCore(long maximumSteps, bool stopAtBreakpoints, ulong frameTarget,
        Action<uint>? beforeInstruction = null, Action<uint, ushort, bool>? onAccess = null)
    {
        EnsureRunnable();
        foreach (MemoryWatchpoint point in Watchpoints)
        {
            point.Validate();
        }
        HardwareEvent? hit = null;
        uint instructionPc = Machine.Cpu.ProgramCounter;
        // Checked on every CPU access: a plain loop over a fixed array allocates nothing.
        MemoryWatchpoint[] watchpoints = Watchpoints.ToArray();
        using IDisposable observation = Machine.Cpu.ObserveMemoryAccesses((address, value, write) =>
        {
            onAccess?.Invoke(address, value, write);
            if (hit is not null || watchpoints.Length == 0)
            {
                return;
            }
            hit = Hit(watchpoints, Machine, instructionPc, address, value, write);
        });
        using IDisposable dma = ObserveDma(access => hit ??= DmaHit(watchpoints, Machine, access, instructionPc), watchpoints.Length > 0);
        string? interrupt = null;
        using IDisposable interrupts = ObserveInterrupts(line =>
        {
            Recorder?.Interrupted(InterruptLine.Name(line));
            if (Interrupts.Contains(line))
            {
                interrupt = InterruptLine.Name(line);
            }
        });
        long steps = 0;
        string reason = "limit";
        while (steps < maximumSteps)
        {
            if (stopAtBreakpoints && Breakpoints.Contains(Machine.Cpu.ProgramCounter))
            {
                reason = "breakpoint";
                break;
            }
            instructionPc = Machine.Cpu.ProgramCounter;
            bool executing = !Machine.Sleeping && !Machine.Waiting;
            if (executing)
            {
                _recent[_recentCount++ % _recent.Length] = instructionPc;
                beforeInstruction?.Invoke(instructionPc);
                Recorder?.BeforeInstruction(Machine, instructionPc);
            }
            int callLength = executing ? CallLength(Machine.PeekInstruction(instructionPc)) : 0;
            uint stackPointer = StackPointer;
            try
            {
                Machine.StepInstruction();
            }
            catch
            {
                _faulted = true;
                throw;
            }
            TrackCalls(callLength, instructionPc, stackPointer);
            steps++;
            if (hit is not null)
            {
                reason = "watchpoint";
                break;
            }
            if (interrupt is not null)
            {
                reason = "interrupt";
                break;
            }
            if (Machine.Frames >= frameTarget)
            {
                reason = "frames";
                break;
            }
        }
        return new(reason, steps, Machine.Cpu.ProgramCounter, Machine.Instructions, Machine.Cycles, Machine.Frames, hit,
            RecentInstructions(), CallStack(), interrupt);
    }

    /// <summary>The last instructions stepped, oldest first, decoded from memory as it is now.</summary>
    private DisassembledInstruction[] RecentInstructions()
    {
        int count = (int)Math.Min(_recentCount, _recent.Length);
        var result = new DisassembledInstruction[count];
        for (int index = 0; index < count; index++)
        {
            uint address = _recent[(_recentCount - count + index) % _recent.Length];
            result[index] = UnspDisassembler.Decode(address, Machine.PeekInstruction);
        }
        return result;
    }

    /// <summary>Decodes <paramref name="count"/> consecutive instructions from <paramref name="address"/>, reading memory without side effects.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is not 1 through 4096.</exception>
    public DisassembledInstruction[] Disassemble(uint address, int count)
    {
        if (count is < 1 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }
        var result = new DisassembledInstruction[count];
        for (int index = 0; index < count; index++)
        {
            result[index] = UnspDisassembler.Decode(address, Machine.PeekInstruction);
            address = (address + (uint)result[index].Words.Length) & UnspArchitecture.ProgramCounterMask;
        }
        return result;
    }

    /// <summary>
    /// Reads <paramref name="count"/> words from <paramref name="address"/> as the CPU sees them, without
    /// side effects: register words are their stored shadows.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The range is not 1 through 4096 words inside the address space.</exception>
    public ushort[] ReadMemory(uint address, int count)
    {
        if (count is < 1 or > 4096 || address > UnspArchitecture.ProgramCounterMask || (uint)count > 0x400000 - address)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }
        return Enumerable.Range(0, count).Select(index => Machine.Peek(address + (uint)index)).ToArray();
    }

    /// <summary>
    /// Return addresses of the calls in progress, innermost first, as stepped
    /// by this session: calls made before it started stepping are not known.
    /// </summary>
    /// <remarks>
    /// Compiled firmware routes most work through shared helpers, so a stop
    /// inside one means little without its callers. Tracking the calls the
    /// session steps is exact, where scanning the stack would also report the
    /// stale frames compiled code leaves in its reserved argument space.
    /// </remarks>
    public uint[] CallStack()
    {
        return _calls.Select(frame => frame.ReturnAddress).ToArray();
    }

    private void EnsureRunnable()
    {
        if (_faulted)
        {
            throw new InvalidOperationException("Execution previously failed; inspect this machine and open a fresh debugger session to run again.");
        }
    }

    private uint StackPointer => Machine.Cpu.State.Registers[0];

    /// <summary>
    /// The length in words of a call instruction, or 0 for any other: CALL with
    /// a 22-bit target is two words, CALL MR (target in R3 and R4) one. Both push
    /// a two-word return frame, PC then SR.
    /// </summary>
    private static int CallLength(ushort opcode)
    {
        // Only extended instructions need the word after the first, and none of them calls.
        return UnspDisassembler.FlowOf(opcode, 0) switch
        {
            InstructionFlow.Call => 2,
            InstructionFlow.CalculatedCall => 1,
            _ => 0
        };
    }

    /// <summary>
    /// Records a stepped call, then forgets calls whose return frame the
    /// stack pointer has risen above: returned, or unwound by a RETI or by
    /// stack adjustment.
    /// </summary>
    private void TrackCalls(int callLength, uint instruction, uint stackPointerBefore)
    {
        if (callLength > 0)
        {
            _calls.Push(((instruction + (uint)callLength) & UnspArchitecture.ProgramCounterMask, (stackPointerBefore - 2) & 0xffff));
        }
        while (_calls.Count > 0 && StackPointer > _calls.Peek().StackPointer)
        {
            _calls.Pop();
        }
    }
}
