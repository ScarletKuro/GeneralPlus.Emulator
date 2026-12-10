// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Blocks that may cross the next event edge. The run loop used to step
/// their instructions one at a time, fetching and decoding each, until the
/// edge; they now run decoded and stop after the instruction that reaches
/// it, where the stepping run loop would call the host.
/// </summary>
/// <remarks>
/// A separate loop rather than a flag in <see cref="ExecuteBlock"/>: the
/// JIT's profile-guided optimization would otherwise mix both callers'
/// profiles, and the common executor ran measurably slower on some games.
/// </remarks>
public sealed partial class UnspCpu
{
    /// <summary>
    /// Run a block, or its prefix up to a bus access after which the run
    /// loop would have something to do, a taken jump, or the instruction
    /// that reaches the event budget. Returns the next program counter, as
    /// <see cref="ExecuteBlock"/>.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private uint ExecuteBlockUntilEvent(DecodedBlock block, uint pc, out int lastCycles, out int executed)
    {
        ref CpuState state = ref _state;
        uint entryPrevious = state.PipelineHazards;
        uint entryOlder = state.PipelineOlderHazards;
        DecodedInstruction[] instructions = block.Instructions;
        _busAccess = false;
        _leaveBlock = false;
        _instructionAccess = 0;
        ref readonly DecodedInstruction first = ref instructions[0];
        int stall = Stalls(in first, entryPrevious, entryOlder);
        int nextStall = instructions.Length > 1
            ? Stalls(in instructions[1], first.Hazards, first.Flushes ? 0 : entryPrevious)
            : 0;
        int cycles = 0;
        int index = 0;
        while (index < instructions.Length)
        {
            ref readonly DecodedInstruction instruction = ref instructions[index];
            cycles = instruction.Cycles + stall;
            stall = nextStall;
            nextStall = 0;
            pc = ExecuteBlockInstruction(in instruction, (pc + instruction.HandlerOffset) & ProgramCounterMask);
            PendingCycles += cycles;
            index++;
            if (_busAccess)
            {
                // As the executor, but the block need not fit: the budget is checked per instruction.
                if ((_instructionAccess & AccessBranchTaken) != 0 || _leaveBlock || StopRequested || ClockChangePending
                    || InterruptAcceptable())
                {
                    break;
                }
                _busAccess = false;
            }
            if (PendingCycles >= EventCycleBudget)
            {
                // The run loop calls the host after this instruction.
                break;
            }
        }

        // As the executor's end of block.
        if ((_instructionAccess & AccessBranchTaken) != 0)
        {
            cycles += 3;
            PendingCycles += 3;
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
        }
        else if (instructions[index - 1].Flushes)
        {
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
        }
        else
        {
            state.PipelineHazards = instructions[index - 1].Hazards;
            state.PipelineOlderHazards = index >= 2 ? instructions[index - 2].Hazards : entryPrevious;
        }
        InstructionCount += (ulong)index;
        RomInstructionCount += (ulong)index * block.RomInstruction;
        SettleBlockEnd(in instructions[index - 1], ref cycles);
        state.CycleBudget = -cycles;
        lastCycles = cycles;
        executed = index;
        return pc;
    }
}
