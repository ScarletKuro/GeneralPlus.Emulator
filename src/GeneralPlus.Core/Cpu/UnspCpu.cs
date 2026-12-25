// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
using System.Runtime.CompilerServices;
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    internal const int SpIndex = 0;
    private const int R1Index = 1;
    private const int R2Index = 2;
    private const int R3Index = 3;
    private const int R4Index = 4;
    internal const int BpIndex = 5;
    internal const int SrIndex = 6;
    internal const int PcIndex = 7;
    private const int SecondaryR1Index = 0;
    private const int SecondaryR2Index = 1;
    private const int SecondaryR3Index = 2;
    private const int SecondaryR4Index = 3;
    /// <summary>Interrupt input line of the FIQ.</summary>
    public const int FiqLine = 0;
    /// <summary>Interrupt input line of IRQ0; IRQn uses line <c>Irq0Line + n</c>.</summary>
    public const int Irq0Line = 1;
    /// <summary>Break input line; accepted by <see cref="SetInterruptLine"/> but has no effect.</summary>
    public const int BreakLine = 9;
    /// <summary>SR bit 9: the N (negative) flag, bit 15 of the last ALU result.</summary>
    public const uint Negative = 0x200;
    /// <summary>SR bit 8: the Z (zero) flag.</summary>
    public const uint Zero = 0x100;
    /// <summary>SR bit 7: the S flag, the signed-comparison result: carry exclusive-or whether the operands' bit 15 differ.</summary>
    public const uint Sign = 0x80;
    /// <summary>SR bit 6: the C (carry) flag.</summary>
    public const uint Carry = 0x40;
    /// <summary>Words in the longest instruction: an extended one with two immediates.</summary>
    internal const uint LongestInstruction = 3;
    internal const int NegativeShift = 9;
    internal const int ZeroShift = 8;
    internal const int SignShift = 7;
    internal const int CarryShift = 6;
    private CpuState _state;
    private CpuBus _bus;
    /// <summary>Base word address of the interrupt vector table: the FIQ vector is at +6 and IRQn's at +8+n.</summary>
    public ushort VectorBase { get; set; } = 0xfff0;

    /// <summary>Invoked with the input line number (<see cref="FiqLine"/> or <see cref="Irq0Line"/> + n) when the CPU enters that interrupt.</summary>
    public Action<int>? InterruptAcknowledged { get; set; }

    /// <summary>Complete CPU state, including flags, interrupt contexts, banked registers and DIVQ progress.</summary>
    /// <remarks>
    /// A reference to the state held inline in the CPU, so the hot execution
    /// paths address registers and flags from the CPU object itself. Under
    /// WebAssembly that is about 8% faster than a separate register array;
    /// the desktop JIT is unaffected.
    /// </remarks>
    public ref CpuState State => ref _state;

    /// <summary>The program counter held in the PC register and the SR code-segment bits.</summary>
    private uint RegisterProgramCounter => ((RegisterAt(SrIndex) & 63) << 16) | RegisterAt(PcIndex);

    /// <summary>Whether instructions are running; bus accesses made now belong to an instruction.</summary>
    internal bool ExecutingInstruction { get; private set; }

    /// <summary>Whether interrupt sampling is deferred after a return from interrupt.</summary>
    internal bool DefersInterruptSample { get; private set; }

    /// <summary>Creates a CPU with zeroed state; call <see cref="Reset"/> to load the reset vector.</summary>
    /// <param name="bus">Memory for accesses the CPU does not map directly.</param>
    /// <param name="layout">Where the chip places the memory the CPU maps directly.</param>
    public UnspCpu(CpuBus bus, UnspMemoryLayout layout)
    {
        ArgumentNullException.ThrowIfNull(bus);
        ArgumentNullException.ThrowIfNull(layout);
        layout.Validate();
        _bus = bus;
        Layout = layout;
        _ramEnd = layout.RamEnd;
        _bootRomStart = layout.BootRomStart;
        _bootRomSize = layout.BootRomEnd - layout.BootRomStart;
        _flashStart = layout.FlashStart;
        _flashSize = layout.FlashEnd - layout.FlashStart;
        _lastBiosAddress = layout.FlashStart - 1;
        _flashWindow = layout.FlashStart | ((ulong)_flashSize << 32);
        for (uint page = 0; page < 64; page++)
        {
            uint address = page * DirectPageSize;
            if (address < layout.RamEnd || address - layout.BootRomStart < _bootRomSize)
            {
                _directReadPages |= 1UL << (int)page;
            }
        }
    }

    /// <summary>A register of the register file, without a bounds check.</summary>
    /// <remarks>
    /// Indexes are the register index constants and 3- or 4-bit opcode fields, all below the
    /// 16 entries. The desktop JIT drops most array bounds checks by itself;
    /// the browser's AOT compiler keeps one at every register access.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref uint RegisterAt(int index)
    {
        return ref Unsafe.Add(ref Unsafe.As<CpuRegisters, uint>(ref _state.Registers), index);
    }

    /// <inheritdoc cref="RegisterAt(int)"/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ref uint RegisterAt(uint index)
    {
        return ref Unsafe.Add(ref Unsafe.As<CpuRegisters, uint>(ref _state.Registers), (nint)index);
    }

    private void SetRegisterProgramCounter(uint value)
    {
        RegisterAt(PcIndex) = value & 65535;
        RegisterAt(SrIndex) = (RegisterAt(SrIndex) & 0xffc0) | ((value >> 16) & 63);
    }

    private void AddLpc(int n)
    {
        SetRegisterProgramCounter(unchecked(RegisterProgramCounter + (uint)n));
    }

    private void AddLpc(uint n)
    {
        SetRegisterProgramCounter(unchecked(RegisterProgramCounter + n));
    }

    private uint LongRegister(int r)
    {
        return ((RegisterAt(SrIndex) << 6) & 0x3f0000) | RegisterAt(r);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort Read16(uint a)
    {
        _instructionAccess |= AccessDataRead;
        AddMemoryWait(a, CpuMemoryAccess.Read);
        return ReadMemory(a & 0x3fffff);
    }

    private ushort Read16(int a)
    {
        return Read16((uint)a);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Write16(uint a, uint v)
    {
        _instructionAccess |= AccessDataWrite;
        AddMemoryWait(a, CpuMemoryAccess.Write);
        WriteMemory(a & 0x3fffff, (ushort)v);
    }

    private void Write16(uint a, int v)
    {
        Write16(a, unchecked((uint)v));
    }

    private static uint Bit(uint v, int n)
    {
        return (v >> n) & 1;
    }

    private static uint Bit(int v, int n)
    {
        return ((uint)v >> n) & 1;
    }

    /// <summary>The shift buffer in use: interrupt handlers have their own.</summary>
    internal ref uint ShiftContext
    {
        get
        {
            if (State.Fiq != 0)
            {
                return ref State.FiqShiftBuffer;
            }

            if (State.Irq != 0 && State.NestedInterrupts == 0)
            {
                return ref State.IrqShiftBuffer;
            }

            return ref State.ShiftBuffer;
        }
    }

    private void StandardIrqCallback(int line)
    {
        InterruptAcknowledged?.Invoke(line);
    }

    /// <summary>
    /// Replaces the CPU state with its reset values: PC loaded from the
    /// layout's reset vector, FIR_MOV on, IRQ priority 8, no division in progress
    /// and every other register and flag cleared.
    /// </summary>
    public void Reset()
    {
        ExecutingInstruction = false;
        _interruptTimingActive = false;
        _state = new()
        {
            FirMove = 1,
            Priority = 8,
            DivisionBit = uint.MaxValue
        };
        _state.Registers[PcIndex] = Read16(Layout.ResetVector);
        if (_executing)
        {
            ReadProgramCounterRegisters();
        }
    }

    /// <summary>Sets the level of an interrupt input; an asserted line is taken at an instruction boundary once its enable, priority and nesting conditions allow.</summary>
    /// <param name="line">Input line: <see cref="FiqLine"/>, <see cref="Irq0Line"/> + n for IRQn (n 0-7), or <see cref="BreakLine"/>, which is ignored.</param>
    /// <param name="asserted">Whether the line is asserted.</param>
    public void SetInterruptLine(int line, bool asserted)
    {
        if ((uint)line > BreakLine)
        {
            throw new ArgumentOutOfRangeException(nameof(line));
        }

        SetStateUnsynced(line, asserted ? 1 : 0);
    }

    /// <summary>Sets the levels of several interrupt inputs at once, as <see cref="SetInterruptLine"/> would one by one.</summary>
    /// <param name="lines">Bit n set for each input line n to set; only <see cref="FiqLine"/> and <see cref="Irq0Line"/> to <see cref="Irq0Line"/> + 7.</param>
    /// <param name="asserted">Bit n set for each of those lines that is asserted.</param>
    public void SetInterruptLines(uint lines, uint asserted)
    {
        const uint interruptLines = (1u << FiqLine) | (0xffu << Irq0Line);
        if ((lines & ~interruptLines) != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lines));
        }

        State.PendingInterrupts = (State.PendingInterrupts & ~lines) | (asserted & lines);
    }

    /// <summary>Data segment (SR bits 15-10): the upper six bits of the 22-bit address for D:-prefixed indirect accesses.</summary>
    public ushort DataSegment
    {
        get => GetDs();
        set => SetDs(value);
    }

    /// <summary>
    /// The FR register as read and written by the FR instructions: AQ (bit 14),
    /// register bank (13), fraction (12), FIR_MOV (11), the active shift buffer
    /// (10-7), FIQ enable (6), IRQ enable (5), IRQ nesting (4) and IRQ priority (3-0).
    /// </summary>
    /// <remarks>Writing a different bank bit swaps R1-R4 with the secondary bank.</remarks>
    public ushort Flags
    {
        get => GetFr();
        set => SetFr(value);
    }

    private void UnimplementedOpcode(ushort op)
    {
        throw new NotSupportedException($"Unsupported opcode {op:x4} at word PC {RegisterProgramCounter - 1:x6}");
    }

    // Flags are computed arithmetically: ALU results vary between iterations,
    // so conditional updates would mispredict on most instructions.
    // Both are inlined explicitly: Native AOT otherwise calls them at every
    // flag update (about 9% of an ALU-heavy workload); the JIT inlines them
    // anyway.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateNzsc(uint value, ushort r0, ushort r1)
    {
        uint carry = Bit(value, 16);
        uint sign = carry ^ Bit(r0 ^ r1, 15);
        uint negative = Bit(value, 15);
        uint zero = (ushort)value == 0 ? 1u : 0u;
        RegisterAt(SrIndex) = (RegisterAt(SrIndex) & ~(Negative | Zero | Sign | Carry))
            | (negative << NegativeShift)
            | (zero << ZeroShift)
            | (sign << SignShift)
            | (carry << CarryShift);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void UpdateNz(uint value)
    {
        uint negative = Bit(value, 15);
        uint zero = (ushort)value == 0 ? 1u : 0u;
        RegisterAt(SrIndex) = (RegisterAt(SrIndex) & ~(Negative | Zero))
            | (negative << NegativeShift)
            | (zero << ZeroShift);
    }

    private void Push(uint value, ref uint reg)
    {
        Write16(reg, (ushort)value);
        reg = (ushort)(reg - 1);
    }

    private ushort Pop(ref uint reg)
    {
        reg = (ushort)(reg + 1);
        return Read16(reg);
    }

    private void TriggerFiq()
    {
        if (State.EnableFiq == 0 || State.Fiq != 0)
        {
            return;
        }

        StandardIrqCallback(FiqLine);
        _interruptCycles += 4;
        ClearPipeline();
        State.Fiq = 1;

        Push(RegisterAt(PcIndex), ref RegisterAt(SpIndex));
        Push(RegisterAt(SrIndex), ref RegisterAt(SpIndex));
        RegisterAt(PcIndex) = Read16(VectorBase + 0x06);
        RegisterAt(SrIndex) = 0;
    }

    private void TriggerIrq(int line)
    {
        if (State.Fiq != 0 || (State.NestedInterrupts == 0 && State.Irq == 1)
            || State.Priority <= line || State.EnableIrq == 0)
        {
            return;
        }

        StandardIrqCallback(Irq0Line + line);
        _interruptCycles += State.NestedInterrupts != 0 ? 5 : 4;
        ClearPipeline();
        State.Irq = 1;

        Push(RegisterAt(PcIndex), ref RegisterAt(SpIndex));
        Push(RegisterAt(SrIndex), ref RegisterAt(SpIndex));
        if (State.NestedInterrupts != 0)
        {
            Push(GetFr(), ref RegisterAt(SpIndex));
        }

        if (State.NestedInterrupts != 0)
        {
            State.Priority = (uint)line;
        }

        RegisterAt(PcIndex) = Read16(VectorBase + 0x08 + line);
        RegisterAt(SrIndex) = 0;
    }

    private void CheckIrqs()
    {
        if (State.PendingInterrupts == 0)
        {
            return;
        }

        for (int i = 0; i <= 8; i++)
        {
            if (Bit(State.PendingInterrupts, i) == 0)
            {
                continue;
            }
            if (i == FiqLine)
            {
                if (State.EnableFiq != 0 && State.Fiq == 0)
                {
                    TriggerFiq();
                    return;
                }
            }
            else if (State.Fiq == 0 && State.EnableIrq != 0
                && (State.NestedInterrupts != 0 || State.Irq == 0) && State.Priority > i - 1)
            {
                TriggerIrq(i - 1);
                return;
            }
        }
    }


    private void SetStateUnsynced(int inputnum, int state)
    {
        State.PendingInterrupts &= ~(1u << inputnum);

        if (state == 0)
        {
            return;
        }

        switch (inputnum)
        {
            case Irq0Line:
            case Irq0Line + 1:
            case Irq0Line + 2:
            case Irq0Line + 3:
            case Irq0Line + 4:
            case Irq0Line + 5:
            case Irq0Line + 6:
            case Irq0Line + 7:
            case FiqLine:
                State.PendingInterrupts |= 1u << inputnum;
                break;
            case BreakLine:
                break;
        }
    }

    private ushort GetDs()
    {
        return (ushort)((RegisterAt(SrIndex) >> 10) & 0x3f);
    }

    /// <summary>
    /// Moves DS (SR bits 15-10) by one when a DS-relative pointer wraps. SR is
    /// a 16-bit register: DS wraps within its six bits and nothing carries above
    /// bit 15. (The reference adds 0x400 to a wider variable, leaving bits that
    /// no guest read sees and that every PC write cleared.)
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void StepDataSegment(int step)
    {
        RegisterAt(SrIndex) = (ushort)(RegisterAt(SrIndex) + (uint)(step << 10));
    }

    private void SetDs(ushort ds)
    {
        RegisterAt(SrIndex) &= 0x03ff;
        RegisterAt(SrIndex) = RegisterAt(SrIndex) | ((uint)(ds & 0x3f) << 10);
    }

    private void SetFr(ushort fr)
    {
        State.Aq = Bit(fr, 14);
        uint oldBank = State.Bank;
        State.Bank = Bit(fr, 13);
        if (State.Bank != oldBank)
        {
            (RegisterAt(R1Index), State.SecondaryBank[SecondaryR1Index]) = (State.SecondaryBank[SecondaryR1Index], RegisterAt(R1Index));
            (RegisterAt(R2Index), State.SecondaryBank[SecondaryR2Index]) = (State.SecondaryBank[SecondaryR2Index], RegisterAt(R2Index));
            (RegisterAt(R3Index), State.SecondaryBank[SecondaryR3Index]) = (State.SecondaryBank[SecondaryR3Index], RegisterAt(R3Index));
            (RegisterAt(R4Index), State.SecondaryBank[SecondaryR4Index]) = (State.SecondaryBank[SecondaryR4Index], RegisterAt(R4Index));
        }
        State.Fraction = Bit(fr, 12);
        State.FirMove = Bit(fr, 11);
        ShiftContext = (uint)((fr >> 7) & 0xf);
        State.EnableFiq = Bit(fr, 6);
        State.EnableIrq = Bit(fr, 5);
        State.NestedInterrupts = Bit(fr, 4);
        State.Priority = (uint)(fr & 0xf);
    }

    private ushort GetFr()
    {
        ushort fr = (ushort)(State.Aq << 14);
        fr = (ushort)(fr | (State.Bank << 13));
        fr = (ushort)(fr | (State.Fraction << 12));
        fr = (ushort)(fr | (State.FirMove << 11));
        fr = (ushort)(fr | (ShiftContext << 7));
        fr = (ushort)(fr | (State.EnableFiq << 6));
        fr = (ushort)(fr | (State.EnableIrq << 5));
        fr = (ushort)(fr | (State.NestedInterrupts << 4));
        fr = (ushort)(fr | State.Priority);
        return fr;
    }
}
