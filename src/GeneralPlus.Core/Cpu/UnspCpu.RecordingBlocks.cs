// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Loop recording through decoded blocks. While the host records a loop
/// iteration (<see cref="ObserveEveryInstruction"/>), the run loop used to
/// fetch, decode and execute every instruction singly; blocks already
/// decoded for the loop now run instead, reporting each instruction to the
/// host as the stepping run loop does. The host's bus observer sees every
/// access, as direct memory access stays suspended while recording.
/// </summary>
public sealed partial class UnspCpu
{
    /// <summary>
    /// The decoded block starting at an address if the cache holds one, without
    /// decoding or reordering: decoding while direct memory is suspended could
    /// cache an empty block for code that has one.
    /// </summary>
    private DecodedBlock? FindCachedBlock(uint pc)
    {
        int set = (int)(pc % BlockCacheSets);
        DecodedBlock? block = _blockCache[set];
        if (block is null || block.Start != pc)
        {
            block = _olderBlocks[set];
            if (block is null || block.Start != pc)
            {
                return null;
            }
        }
        return block.Instructions.Length == 0 ? null : block;
    }

    /// <summary>
    /// Run a block while the host records, reporting every instruction but the
    /// last as the stepping run loop would. The block stops after an
    /// instruction where that loop would first have something else to do
    /// (a clock change, an edge, a pending interrupt, a stop, a taken jump,
    /// the recording's end) or at its last instruction; the run loop then
    /// handles and reports that instruction itself, as after a single step.
    /// </summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private uint ExecuteBlockRecording(ICpuHost host, DecodedBlock block, uint pc, out int lastCycles, out int executed)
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
        int cycles;
        int index = 0;
        while (true)
        {
            ref readonly DecodedInstruction instruction = ref instructions[index];
            cycles = instruction.Cycles + stall;
            stall = nextStall;
            nextStall = 0;
            pc = ExecuteBlockInstruction(in instruction, (pc + instruction.HandlerOffset) & ProgramCounterMask);
            PendingCycles += cycles;
            index++;
            // Counted per instruction: the host reads the count while recording.
            InstructionCount++;
            RomInstructionCount += block.RomInstruction;
            if (index == instructions.Length || (_instructionAccess & AccessBranchTaken) != 0 || _leaveBlock || StopRequested
                || ClockChangePending || PendingCycles >= EventCycleBudget || _state.PendingInterrupts != 0)
            {
                break;
            }
            ReportLoopInstruction(host, pc, cycles, 0, block.RomInstruction);
            if (!ObserveEveryInstruction)
            {
                // The host ended the recording (an iteration too long to record).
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
        SettleBlockEnd(in instructions[index - 1], ref cycles);
        state.CycleBudget = -cycles;
        lastCycles = cycles;
        executed = index;
        return pc;
    }
}
