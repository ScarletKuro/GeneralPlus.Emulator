// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices;

namespace GeneralPlus.Diagnostics;

/// <summary>A bounded, persistent guest debugger. Every step uses the machine scheduler.</summary>
public sealed class DebugSession(Gpl951xx machine, HandheldControls controls)
{
    public Gpl951xx Machine { get; } = machine;
    public DeviceInputs Inputs { get; } = new(machine, controls);
    public HashSet<uint> Breakpoints { get; } = [];
    public List<MemoryWatchpoint> Watchpoints { get; } = [];
    // Calls in progress, innermost on top: each call's return address and
    // the stack pointer just after it pushed its return frame.
    private readonly Stack<(uint ReturnAddress, uint StackPointer)> _calls = new();
    private readonly Queue<DisassembledInstruction> _recent = new();
    private bool _faulted;

    public DebugStop Run(int maximumSteps, bool stopAtBreakpoints = true)
    {
        if (_faulted)
        {
            throw new InvalidOperationException("Execution previously failed; inspect this machine and open a fresh debugger session to run again.");
        }
        if (maximumSteps is < 1 or > 10000000)
        {
            throw new ArgumentOutOfRangeException(nameof(maximumSteps), "Use 1 through 10000000 scheduler steps per command.");
        }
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
            if (hit is not null)
            {
                return;
            }
            foreach (MemoryWatchpoint point in watchpoints)
            {
                if (point.Matches(address, write))
                {
                    hit = new HardwareEvent(Machine.Cycles, instructionPc, address, value, write);
                    return;
                }
            }
        });
        int steps = 0;
        string reason = "limit";
        while (steps < maximumSteps)
        {
            if (stopAtBreakpoints && Breakpoints.Contains(Machine.Cpu.ProgramCounter))
            {
                reason = "breakpoint";
                break;
            }
            if (!Machine.Sleeping && !Machine.Waiting)
            {
                if (_recent.Count == 64)
                {
                    _recent.Dequeue();
                }
                _recent.Enqueue(UnspDisassembler.Decode(Machine.Cpu.ProgramCounter, Machine.Bus.Peek));
            }
            instructionPc = Machine.Cpu.ProgramCounter;
            bool call = !Machine.Sleeping && !Machine.Waiting && IsCall(Machine.Bus.Peek(instructionPc));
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
            TrackCalls(call, instructionPc, stackPointer);
            steps++;
            if (hit is not null)
            {
                reason = "watchpoint";
                break;
            }
        }
        Machine.Render();
        return new(reason, steps, Machine.Cpu.ProgramCounter, Machine.Instructions, Machine.Cycles, hit, _recent.ToArray(),
            CallStack());
    }

    public DisassembledInstruction[] Disassemble(uint address, int count)
    {
        if (count is < 1 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }
        var result = new DisassembledInstruction[count];
        for (int index = 0; index < count; index++)
        {
            result[index] = UnspDisassembler.Decode(address, Machine.Bus.Peek);
            address = (address + (uint)result[index].Words.Length) & MemoryBus.AddressMask;
        }
        return result;
    }

    public ushort[] ReadMemory(uint address, int count)
    {
        if (count is < 1 or > 4096 || address > MemoryBus.AddressMask || (uint)count > 0x400000 - address)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }
        return Enumerable.Range(0, count).Select(index => Machine.Bus.Peek(address + (uint)index)).ToArray();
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

    private uint StackPointer => Machine.Cpu.State.Registers[0];

    /// <summary>CALL with a 22-bit target: the return frame is two words, PC then SR.</summary>
    private static bool IsCall(ushort opcode)
    {
        return (opcode & 0xf3c0) == 0xf040;
    }

    /// <summary>
    /// Records a stepped call, then forgets calls whose return frame the
    /// stack pointer has risen above: returned, or unwound by a RETI or by
    /// stack adjustment.
    /// </summary>
    private void TrackCalls(bool call, uint instruction, uint stackPointerBefore)
    {
        if (call)
        {
            _calls.Push(((instruction + 2) & MemoryBus.AddressMask, (stackPointerBefore - 2) & 0xffff));
        }
        while (_calls.Count > 0 && StackPointer > _calls.Peek().StackPointer)
        {
            _calls.Pop();
        }
    }
}
