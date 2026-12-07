// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from Generalplus unSP Programmer's Guide v1.0,
// sections 6.1/6.3 and Appendix D (unSP 2.0 cycle formulas).
using System.Runtime.CompilerServices;

namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    // What the executing instruction did, as bits of one word that is
    // cleared before each instruction. A data write uses its pipeline hazard
    // bit so it passes to the pipeline unchanged.
    private const uint AccessDataRead = 1;
    private const uint AccessBranchTaken = 2;
    private const uint AccessBackwardBranch = 4;
    private const uint AccessDataWrite = PipelineHazards.DataWrite;

    private static readonly InstructionTiming[] BaseTimings = CreateTimingTable();
    private static readonly InstructionTiming[] ExtendedTimings = CreateExtendedTimingTable();

    private InstructionTiming _instructionTiming;
    private uint _instructionAccess;
    private bool _executingInstructions;
    private bool _interruptTimingActive;
    private int _memoryWaits;
    private int _interruptCycles;
    private bool _deferInterruptSample;

    /// <summary>The executed instruction took a backward branch.</summary>
    internal bool BackwardBranchTaken => (_instructionAccess & AccessBackwardBranch) != 0;

    internal int SampleInterrupts(bool ignoreReturnDelay = false)
    {
        // Usually no line is asserted. Lines also often stay asserted while
        // masked (inside a handler or with IRQs disabled); skip the line scan
        // when none could be accepted.
        uint pending = State.PendingInterrupts;
        if (pending == 0 || (pending & AcceptableInterruptLines()) == 0)
        {
            return 0;
        }
        _interruptCycles = 0;
        _interruptTimingActive = true;
        if (ignoreReturnDelay || !_deferInterruptSample)
        {
            // Interrupt entry pushes PC and SR and loads the vector.
            WriteProgramCounterRegisters();
            CheckIrqs();
            if (_executing)
            {
                ReadProgramCounterRegisters();
            }
        }
        _interruptTimingActive = false;
        State.CycleBudget -= _interruptCycles;
        return _interruptCycles;
    }

    /// <summary>
    /// Interrupt lines that CheckIrqs would accept in the current CPU state:
    /// FIQ when enabled and not active; IRQ lines whose index is within the
    /// priority limit when IRQs are enabled, no FIQ is active and either no
    /// IRQ is active or nesting is enabled.
    /// </summary>
    private uint AcceptableInterruptLines()
    {
        ref CpuState state = ref _state;
        uint lines = state.EnableFiq != 0 && state.Fiq == 0 ? 1u : 0u;
        if (state.Fiq == 0 && state.EnableIrq != 0 && (state.NestedInterrupts != 0 || state.Irq == 0))
        {
            // IRQ line i (bit i + 1) requires Priority > i.
            uint priority = Math.Min(state.Priority, 8u);
            lines |= ((1u << (int)priority) - 1) << 1;
        }
        return lines;
    }

    /// <summary>Additional CPU cycles imposed by the memory controller; zero means ready without wait states.</summary>
    public Func<uint, CpuMemoryAccess, int>? MemoryWaitCycles { get; set; }

    /// <summary>Identifies shared memory buses for parallel MULS operands. Equal identifiers contend.</summary>
    public Func<uint, int>? MemoryRegion { get; set; }

    private ushort ReadInstructionWord()
    {
        return ReadInstructionWord(RegisterProgramCounter);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadInstructionWord(uint address)
    {
        AddMemoryWait(address, CpuMemoryAccess.Instruction);
        return ReadMemory(address);
    }

    /// <summary>Charge memory-controller wait cycles for an access, when a wait model is configured.</summary>
    /// <remarks>
    /// The machine configures none, so this is a null check on every fetch and
    /// data access. Ahead-of-time compilers do not inline the full charge, so it
    /// lives out of line.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddMemoryWait(uint address, CpuMemoryAccess access)
    {
        if (MemoryWaitCycles is not null)
        {
            ChargeMemoryWait(address, access);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void ChargeMemoryWait(uint address, CpuMemoryAccess access)
    {
        Func<uint, CpuMemoryAccess, int>? memoryWaitCycles = MemoryWaitCycles;
        if (memoryWaitCycles is null || (!_executingInstructions && !_interruptTimingActive))
        {
            return;
        }
        int waits = memoryWaitCycles(address & 0x3fffff, access);
        if (waits < 0)
        {
            throw new InvalidOperationException("Memory wait cycles cannot be negative.");
        }
        if (_interruptTimingActive)
        {
            _interruptCycles = checked(_interruptCycles + waits);
        }
        else
        {
            _memoryWaits = checked(_memoryWaits + waits);
        }
    }

    private static uint RegisterMask(int register)
    {
        return 1u << register;
    }

    /// <summary>
    /// Section 6.3 dependency stalls and Appendix D branch costs for the
    /// completed instruction; advances the pipeline.
    /// </summary>
    /// <remarks>
    /// Each one-cycle dependency (read-after-write or branch, address and
    /// shifter operands, jump targets, early carry, bank changes, multiplier
    /// results) is a mask test against the hazards one or two instructions
    /// back. Stalls overlap rather than add, except that multiplier results
    /// read right after the multiply wait two cycles.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private int FinishInstructionTiming(uint bankBefore, uint programCounter)
    {
        ref readonly InstructionTiming timing = ref _instructionTiming;
        ref CpuState state = ref _state;
        uint access = _instructionAccess;
        uint previous = state.PipelineHazards;
        // A data read waits for a data write or a branch just before it.
        uint previousStalls = timing.PreviousStalls
            | ((access & AccessDataRead) * (PipelineHazards.DataWrite | PipelineHazards.Branch));
        uint dependencies = (previous & previousStalls) | (state.PipelineOlderHazards & timing.OlderStalls);
        int stalls = (dependencies != 0 ? 1 : 0)
            + ((previous & timing.PreviousStalls & PipelineHazards.Multiply) != 0 ? 1 : 0);

        bool branchTaken = (access & AccessBranchTaken) != 0;
        if (MemoryWaitCycles is not null && (timing.Has(TimingTraits.TargetFetch) || branchTaken))
        {
            // Appendix D includes a second program-memory access for taken
            // branches/register transfers. Charge it without speculative I/O.
            AddMemoryWait(programCounter, CpuMemoryAccess.Instruction);
        }
        int cycles = checked(timing.Cycles + stalls + _memoryWaits) + (branchTaken ? 3 : 0);
        if (branchTaken || timing.Has(TimingTraits.Flush))
        {
            state.PipelineHazards = 0;
            state.PipelineOlderHazards = 0;
        }
        else
        {
            state.PipelineOlderHazards = previous;
            state.PipelineHazards = timing.Hazards
                | (access & AccessDataWrite)
                | (bankBefore != state.Bank ? PipelineHazards.BankChange : 0);
        }
        return cycles;
    }

    internal void ClearPipeline()
    {
        State.PipelineHazards = 0;
        State.PipelineOlderHazards = 0;
    }

    private static InstructionTiming[] CreateTimingTable()
    {
        var table = new InstructionTiming[65536];
        for (int opcode = 0; opcode < table.Length; opcode++)
        {
            table[opcode] = InstructionTiming.From(DescribeInstruction((ushort)opcode));
        }
        return table;
    }

    /// <summary>Timing of extended (0xff80 group) instructions, indexed by their second word.</summary>
    private static InstructionTiming[] CreateExtendedTimingTable()
    {
        var table = new InstructionTiming[65536];
        for (int word = 0; word < table.Length; word++)
        {
            table[word] = InstructionTiming.From(DescribeExtendedTiming((ushort)word));
        }
        return table;
    }

    private static InstructionTimingInfo DescribeInstruction(ushort op)
    {
        int operation = op >> 12;
        int destination = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        int form = (op >> 3) & 7;
        int source = op & 7;
        var timing = new InstructionTimingInfo { Cycles = 1 };

        if (operation < 15 && destination == 7 && mode < 2)
        {
            timing.Branch = true;
            return timing;
        }
        if (operation == 15)
        {
            return DescribeControlTiming(op);
        }
        if (operation == 14)
        {
            return DescribeBitAndShiftTiming(op);
        }
        if (operation == 13 && mode == 2)
        {
            timing.Cycles = 1 + form;
            timing.Reads = RegisterMask(source);
            timing.AddressReads = timing.Reads;
            timing.Writes = timing.Reads;
            for (int index = 0; index < form; index++)
            {
                timing.Reads |= RegisterMask(destination - index);
            }
            return timing;
        }
        if (operation == 9 && mode == 2)
        {
            timing.Reads = RegisterMask(source);
            timing.AddressReads = timing.Reads;
            timing.Writes = timing.Reads;
            for (int index = 1; index <= form; index++)
            {
                timing.Writes |= RegisterMask(destination + index);
            }
            timing.Cycles = 2 + form;
            if (op == 0x9a90 || op == 0x9a98)
            {
                // Appendix D gives 2 + PM + 2*DM for RETF/RETI,
                // 3 + PM + 3*DM for a nested return.
                timing.Cycles = 2;
                timing.Flush = true;
            }
            return timing;
        }

        timing.Reads = operation == 9 ? 0 : RegisterMask(destination);
        timing.Writes = operation is 4 or 12 or 13 ? 0 : RegisterMask(destination);
        timing.WritesCarry = operation <= 4 || operation == 6;
        switch (mode)
        {
            case 0:
                timing.Cycles = operation == 13 ? 1 : 2;
                timing.AddressReads = RegisterMask(BpIndex);
                break;
            case 3:
                timing.Cycles = (form & 3) == 3 ? 3 : 2;
                timing.AddressReads = RegisterMask(source);
                if ((form & 4) != 0)
                {
                    timing.AddressReads |= RegisterMask(SrIndex);
                }
                if ((form & 3) != 0)
                {
                    timing.Writes |= RegisterMask(source);
                }
                break;
            case 4:
                if (form is >= 1 and <= 3)
                {
                    timing.Cycles = 2;
                    if (form is 1 or 2)
                    {
                        timing.Reads = operation == 9 ? 0 : RegisterMask(source);
                    }
                    else
                    {
                        timing.Reads |= RegisterMask(source);
                    }
                }
                else
                {
                    timing.Reads |= RegisterMask(source);
                    if (form >= 4)
                    {
                        timing.ShiftReads = RegisterMask(source);
                    }
                }
                break;
            case 5:
            case 6:
                timing.Reads |= RegisterMask(source);
                timing.ShiftReads = RegisterMask(source);
                timing.ReadsCarryEarly = mode == 6;
                break;
        }
        timing.Reads |= timing.AddressReads;
        if (operation == 13)
        {
            timing.Reads |= RegisterMask(destination);
        }
        if ((timing.Writes & RegisterMask(PcIndex)) != 0)
        {
            timing.Cycles += 2;
            timing.Flush = true;
        }
        return timing;
    }
}
