// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from Generalplus unSP Programmer's Guide v1.0,
// sections 6.1/6.3 and Appendix D (unSP 2.0 cycle formulas).
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    private const uint PipelineDataWrite = 1;
    private const uint PipelineBranch = 2;
    private const uint PipelineMultiply = 4;
    private const uint PipelineBankChange = 8;
    private const uint PipelineCarryWrite = 16;
    private static readonly InstructionTiming[] BaseTimings = CreateTimingTable();

    private InstructionTiming _instructionTiming;
    private bool _timingActive;
    private bool _interruptTimingActive;
    private bool _dataRead;
    private bool _dataWrite;
    private bool _branchTaken;
    private int _memoryWaits;
    private int _interruptCycles;
    private bool _deferInterruptSample;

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
            check_irqs();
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
    /// Interrupt lines that check_irqs would accept in the current CPU state:
    /// FIQ when enabled and not active; IRQ lines whose index is within the
    /// priority limit when IRQs are enabled, no FIQ is active and either no
    /// IRQ is active or nesting is enabled.
    /// </summary>
    private uint AcceptableInterruptLines()
    {
        CpuState state = State;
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

    private ushort ReadInstructionWord(uint address)
    {
        AddMemoryWait(address, CpuMemoryAccess.Instruction);
        return ReadMemory(address);
    }

    private void AddMemoryWait(uint address, CpuMemoryAccess access)
    {
        Func<uint, CpuMemoryAccess, int>? memoryWaitCycles = MemoryWaitCycles;
        if (memoryWaitCycles is null || !_timingActive && !_interruptTimingActive)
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

    private int FinishInstructionTiming(uint bankBefore, uint programCounter)
    {
        ref readonly InstructionTiming timing = ref _instructionTiming;
        CpuState state = State;
        uint previous = state.PipelineWrites;
        uint older = state.PipelineOlderWrites;
        uint flags = state.PipelineFlags;
        uint olderFlags = state.PipelineOlderFlags;

        // Section 6.3: one-cycle stalls for read-after-write/branch, address
        // and shifter operands, jump targets, early carry and bank changes.
        int stalls = 0;
        if (_dataRead && (flags & (PipelineDataWrite | PipelineBranch)) != 0)
        {
            stalls = 1;
        }
        if ((previous & timing.EarlyReads) != 0
            || ((previous | older) & timing.TargetReads) != 0
            || timing.Has(TimingTraits.ReadsCarryEarly) && (flags & PipelineCarryWrite) != 0)
        {
            stalls = Math.Max(stalls, 1);
        }
        // Multiplier results forward after two cycles.
        if (timing.Has(TimingTraits.ReadsMultiplyResults))
        {
            if ((flags & PipelineMultiply) != 0)
            {
                stalls = Math.Max(stalls, 2);
            }
            else if ((olderFlags & PipelineMultiply) != 0)
            {
                stalls = Math.Max(stalls, 1);
            }
        }
        if (timing.Has(TimingTraits.ReadsBankedRegisters) && ((flags | olderFlags) & PipelineBankChange) != 0)
        {
            stalls = Math.Max(stalls, 1);
        }

        bool branch = timing.Has(TimingTraits.Branch);
        bool branchTaken = branch && _branchTaken;
        if (MemoryWaitCycles is not null && (timing.Has(TimingTraits.TargetFetch) || branchTaken))
        {
            // Appendix D includes a second program-memory access for taken
            // branches/register transfers. Charge it without speculative I/O.
            AddMemoryWait(programCounter, CpuMemoryAccess.Instruction);
        }
        int cycles = checked(timing.Cycles + stalls + _memoryWaits) + (branchTaken ? 3 : 0);
        if (branchTaken || timing.Has(TimingTraits.Flush))
        {
            ClearPipeline();
        }
        else
        {
            state.PipelineOlderWrites = previous;
            state.PipelineOlderFlags = flags;
            state.PipelineWrites = timing.Writes;
            state.PipelineFlags = (_dataWrite ? PipelineDataWrite : 0)
                | (branch ? PipelineBranch : 0)
                | (timing.Has(TimingTraits.Multiply) ? PipelineMultiply : 0)
                | (bankBefore != state.Bank ? PipelineBankChange : 0)
                | (timing.Has(TimingTraits.WritesCarry) ? PipelineCarryWrite : 0);
        }
        return cycles;
    }

    internal void ClearPipeline()
    {
        State.PipelineWrites = 0;
        State.PipelineOlderWrites = 0;
        State.PipelineFlags = 0;
        State.PipelineOlderFlags = 0;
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

    private static InstructionTimingInfo DescribeInstruction(ushort op)
    {
        int operation = op >> 12;
        int destination = op >> 9 & 7;
        int mode = op >> 6 & 7;
        int form = op >> 3 & 7;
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
                timing.AddressReads = RegisterMask(REG_BP);
                break;
            case 3:
                timing.Cycles = (form & 3) == 3 ? 3 : 2;
                timing.AddressReads = RegisterMask(source);
                if ((form & 4) != 0)
                {
                    timing.AddressReads |= RegisterMask(REG_SR);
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
        if ((timing.Writes & RegisterMask(REG_PC)) != 0)
        {
            timing.Cycles += 2;
            timing.Flush = true;
        }
        return timing;
    }
}
