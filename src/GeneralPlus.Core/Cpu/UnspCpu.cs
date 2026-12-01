// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
using System.Numerics;
namespace GeneralPlus.Core.Cpu;

public sealed partial class UnspCpu
{
    private const int REG_SP = 0;
    private const int REG_R1 = 1;
    private const int REG_R2 = 2;
    private const int REG_R3 = 3;
    private const int REG_R4 = 4;
    private const int REG_BP = 5;
    private const int REG_SR = 6;
    private const int REG_PC = 7;
    private const int REG_SR1 = 0;
    private const int REG_SR2 = 1;
    private const int REG_SR3 = 2;
    private const int REG_SR4 = 3;
    public const int FiqLine = 0;
    public const int Irq0Line = 1;
    public const int BreakLine = 9;
    private const int UNSP_FIQ_LINE = 0;
    private const int UNSP_IRQ0_LINE = 1;
    private const int UNSP_IRQ1_LINE = 2;
    private const int UNSP_IRQ2_LINE = 3;
    private const int UNSP_IRQ3_LINE = 4;
    private const int UNSP_IRQ4_LINE = 5;
    private const int UNSP_IRQ5_LINE = 6;
    private const int UNSP_IRQ6_LINE = 7;
    private const int UNSP_IRQ7_LINE = 8;
    private const int UNSP_BRK_LINE = 9;
    public const uint Negative = 0x200;
    public const uint Zero = 0x100;
    public const uint Sign = 0x80;
    public const uint Carry = 0x40;
    private const int UNSP_N_SHIFT = 9;
    private const int UNSP_Z_SHIFT = 8;
    private const int UNSP_S_SHIFT = 7;
    private const int UNSP_C_SHIFT = 6;
    private const uint UNSP_N = Negative;
    private const uint UNSP_Z = Zero;
    private const uint UNSP_S = Sign;
    private const uint UNSP_C = Carry;
    private readonly Func<uint, ushort> _read;
    private readonly Action<uint, ushort> _write;
    private const int m_iso = 20;
    public ushort VectorBase { get; set; } = 0xfff0;
    public InstructionTiming Timing { get; set; }

    public Action<int>? InterruptAcknowledged
    {
        get;
        set;
    }

    public CpuState State
    {
        get;
        private set;
    } = new();

    public UnspCpu(Func<uint, ushort> read, Action<uint, ushort> write)
    {
        _read = read ?? throw new ArgumentNullException(nameof(read));
        _write = write ?? throw new ArgumentNullException(nameof(write));
    }

    public uint ProgramCounter => ((State.Registers[REG_SR] & 63) << 16) | State.Registers[REG_PC];

    public void SetProgramCounter(uint value)
    {
        State.Registers[REG_PC] = value & 65535;
        State.Registers[REG_SR] = (State.Registers[REG_SR] & 0xffc0) | ((value >> 16) & 63);
    }

    private void add_lpc(int n)
    {
        SetProgramCounter(unchecked(ProgramCounter + (uint)n));
    }

    private void add_lpc(uint n)
    {
        SetProgramCounter(unchecked(ProgramCounter + n));
    }

    private uint LongRegister(int r)
    {
        return ((State.Registers[REG_SR] << 6) & 0x3f0000) | State.Registers[r];
    }

    private ushort Read16(uint a)
    {
        return _read(a & 0x3fffff);
    }

    private ushort Read16(int a)
    {
        return Read16((uint)a);
    }

    private void Write16(uint a, uint v)
    {
        _write(a & 0x3fffff, (ushort)v);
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

    private ref uint ShiftContext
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

    private void standard_irq_callback(int line, uint pc)
    {
        // C++ accepts this PC argument but deliberately ignores it as well.
        InterruptAcknowledged?.Invoke(line);
    }

    public void Reset()
    {
        State = new()
        {
            Registers =
            {
                [REG_PC] = Read16(0x8fff)
            },
            FirMove = 1,
            Priority = 8,
            DivisionBit = uint.MaxValue
        };
    }

    public int Step()
    {
        State.CycleBudget = 0;
        ushort op = Read16(ProgramCounter);
        add_lpc(1);
        execute_one(op);
        if (op != 0x9a98)
        {
            check_irqs();
        }

        int cycles = Math.Max(1, -State.CycleBudget);
        // The inherited table models the older non-pipelined core. This
        // conservative throughput estimate retains relative instruction costs;
        // an instruction-by-instruction 2.0 timing table remains undocumented.
        return Timing == InstructionTiming.PipelinedEstimate ? (cycles + 1) / 2 : cycles;
    }

    public void SetInterruptLine(int line, bool asserted)
    {
        if ((uint)line > BreakLine)
        {
            throw new ArgumentOutOfRangeException(nameof(line));
        }

        set_state_unsynced(line, asserted ? 1 : 0);
    }

    public ushort DataSegment
    {
        get => get_ds();
        set => set_ds(value);
    }

    public ushort Flags
    {
        get => get_fr();
        set => set_fr(value);
    }

    private void unimplemented_opcode(ushort op)
    {
        throw new NotSupportedException($"Unsupported opcode {op:x4} at word PC {ProgramCounter - 1:x6}");
    }

    private void unimplemented_opcode(ushort op, ushort extra)
    {
        // Extra instruction words are also ignored by the native diagnostic overloads.
        unimplemented_opcode(op);
    }

    private void unimplemented_opcode(ushort op, ushort extra, ushort extra2)
    {
        // Preserve the native overload's signature and primary-opcode diagnostic.
        unimplemented_opcode(op);
    }

    private void update_nzsc(uint value, ushort r0, ushort r1)
    {
        State.Registers[REG_SR] &= ~(UNSP_N | UNSP_Z | UNSP_S | UNSP_C);
        if (Bit(value, 16) != Bit((r0 ^ r1), 15))
        {
            State.Registers[REG_SR] |= UNSP_S;
        }

        if ((Bit(value, 15)) != 0)
        {
            State.Registers[REG_SR] |= UNSP_N;
        }

        if ((ushort)value == 0)
        {
            State.Registers[REG_SR] |= UNSP_Z;
        }

        if ((Bit(value, 16)) != 0)
        {
            State.Registers[REG_SR] |= UNSP_C;
        }
    }

    private void update_nz(uint value)
    {
        State.Registers[REG_SR] &= ~(UNSP_N | UNSP_Z);
        if ((value & 0x8000) != 0)
        {
            State.Registers[REG_SR] |= UNSP_N;
        }

        if ((ushort)value == 0)
        {
            State.Registers[REG_SR] |= UNSP_Z;
        }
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

    private void trigger_fiq()
    {
        if ((State.EnableFiq == 0) || State.Fiq != 0)
        {
            return;
        }

        standard_irq_callback(UNSP_FIQ_LINE, State.Registers[REG_PC]);
        State.Fiq = 1;

        Push(State.Registers[REG_PC], ref State.Registers[REG_SP]);
        Push(State.Registers[REG_SR], ref State.Registers[REG_SP]);
        State.Registers[REG_PC] = Read16(VectorBase + 0x06);
        State.Registers[REG_SR] = 0;
    }

    private void trigger_irq(int line)
    {
        if ((State.NestedInterrupts == 0 && State.Irq == 1) || State.Priority <= line || (State.EnableIrq == 0))
        {
            return;
        }

        standard_irq_callback(UNSP_IRQ0_LINE + line, State.Registers[REG_PC]);
        State.Irq = 1;

        Push(State.Registers[REG_PC], ref State.Registers[REG_SP]);
        Push(State.Registers[REG_SR], ref State.Registers[REG_SP]);
        if ((State.NestedInterrupts) != 0)
        {
            Push(get_fr(), ref State.Registers[REG_SP]);
        }

        if ((State.NestedInterrupts) != 0)
        {
            State.Priority = (uint)(line);
        }

        State.Registers[REG_PC] = Read16(VectorBase + 0x08 + line);
        State.Registers[REG_SR] = 0;
    }

    private void check_irqs()
    {
        if (State.PendingInterrupts == 0)
        {
            return;
        }

        int highest_irq = -1;
        for (int i = 0; i <= 8; i++)
        {
            if ((Bit(State.PendingInterrupts, i)) != 0)
            {
                highest_irq = i;
                break;
            }
        }

        if (highest_irq == UNSP_FIQ_LINE)
        {
            trigger_fiq();
        }
        else
        {
            trigger_irq(highest_irq - 1);
        }
    }


    private void execute_one(ushort op)
    {
        ushort op0 = (ushort)((op >> 12) & 15);
        ushort opa = (ushort)((op >> 9) & 7);
        ushort op1 = (ushort)((op >> 6) & 7);

        if (op0 == 0xf)
        {
            execute_fxxx_group(op);
            return;
        }

        if (op0 < 0xf && opa == 0x7 && op1 < 2)
        {
            execute_jumps(op);
            return;
        }

        if (op0 == 0xe)
        {
            execute_exxx_group(op);
            return;
        }

        execute_remaining(op);
    }

    private void set_state_unsynced(int inputnum, int state)
    {
        State.PendingInterrupts = (uint)(State.PendingInterrupts & (~(1u << inputnum)));

        if (state == 0)
        {
            return;
        }

        switch (inputnum)
        {
            case UNSP_IRQ0_LINE:
            case UNSP_IRQ1_LINE:
            case UNSP_IRQ2_LINE:
            case UNSP_IRQ3_LINE:
            case UNSP_IRQ4_LINE:
            case UNSP_IRQ5_LINE:
            case UNSP_IRQ6_LINE:
            case UNSP_IRQ7_LINE:
            case UNSP_FIQ_LINE:
                State.PendingInterrupts = (uint)(State.PendingInterrupts | ((1u << inputnum)));
                break;
            case UNSP_BRK_LINE:
                break;
        }
    }

    private ushort get_ds()
    {
        return (ushort)((State.Registers[REG_SR] >> 10) & 0x3f);
    }

    private void set_ds(ushort ds)
    {
        State.Registers[REG_SR] &= 0x03ff;
        State.Registers[REG_SR] = (uint)(State.Registers[REG_SR] | ((uint)(ds & 0x3f) << 10));
    }

    private void set_fr(ushort fr)
    {
        State.Aq = Bit(fr, 14);
        uint old_bank = State.Bank;
        State.Bank = Bit(fr, 13);
        if (State.Bank != old_bank)
        {
            (State.Registers[REG_R1], State.SecondaryBank[REG_SR1]) = (State.SecondaryBank[REG_SR1], State.Registers[REG_R1]);
            (State.Registers[REG_R2], State.SecondaryBank[REG_SR2]) = (State.SecondaryBank[REG_SR2], State.Registers[REG_R2]);
            (State.Registers[REG_R3], State.SecondaryBank[REG_SR3]) = (State.SecondaryBank[REG_SR3], State.Registers[REG_R3]);
            (State.Registers[REG_R4], State.SecondaryBank[REG_SR4]) = (State.SecondaryBank[REG_SR4], State.Registers[REG_R4]);
        }
        State.Fraction = Bit(fr, 12);
        State.FirMove = Bit(fr, 11);
        ShiftContext = (uint)((fr >> 7) & 0xf);
        State.EnableFiq = Bit(fr, 6);
        State.EnableIrq = Bit(fr, 5);
        State.NestedInterrupts = Bit(fr, 4);
        State.Priority = (uint)(fr & 0xf);
    }

    private ushort get_fr()
    {
        ushort fr = (ushort)(State.Aq << 14);
        fr = (ushort)(fr | (State.Bank << 13));
        fr = (ushort)(fr | (State.Fraction << 12));
        fr = (ushort)(fr | (State.FirMove << 11));
        fr = (ushort)(fr | (ShiftContext << 7));
        fr = (ushort)(fr | (State.EnableFiq << 6));
        fr = (ushort)(fr | (State.EnableIrq << 5));
        fr = (ushort)(fr | (State.NestedInterrupts << 4));
        fr = (ushort)(fr | (State.Priority));
        return fr;
    }

    // license:GPL-2.0+
    // copyright-holders:Segher Boessenkool, Ryan Holtz, David Haywood

    private void execute_remaining(ushort op)
    {
        uint lres = 0;
        ushort r0 = 0;
        ushort r1 = 0;
        uint r2 = 0;

        ushort op0 = (ushort)((op >> 12) & 15);
        ushort opa = (ushort)((op >> 9) & 7);
        ushort op1 = (ushort)((op >> 6) & 7);
        ushort opn = (ushort)((op >> 3) & 7);
        ushort opb = (ushort)(op & 7);

        byte lower_op = (byte)((op1 << 4) | op0);

        if (lower_op == 0x2d) // Push
        {
            r0 = opn;
            r1 = opa;
            State.CycleBudget -= 4 + 2 * r0;

            while (r0-- != 0)
            {
                Push(State.Registers[r1--], ref State.Registers[opb]);
            }
            return;
        }

        if (lower_op == 0x29)
        {
            if (op == 0x9a98) // reti
            {
                State.CycleBudget -= 8;
                if ((State.NestedInterrupts) != 0)
                {
                    set_fr(Pop(ref State.Registers[REG_SP]));
                }

                State.Registers[REG_SR] = Pop(ref State.Registers[REG_SP]);
                State.Registers[REG_PC] = Pop(ref State.Registers[REG_SP]);

                if ((State.Fiq) != 0)
                {
                    State.Fiq = 0;
                }
                else if ((State.Irq) != 0)
                {
                    State.Irq = 0;
                }
                return;
            }

            // pop
            r0 = opn;
            r1 = opa;
            State.CycleBudget -= 4 + 2 * r0;

            while (r0-- != 0)
            {
                State.Registers[++r1] = Pop(ref State.Registers[opb]);
            }
            return;
        }

        // At this point, we should be dealing solely with ALU ops.

        r0 = (ushort)(State.Registers[opa]);

        switch (op1)
        {
            case 0x00: // r, [bp+imm6]
                State.CycleBudget -= 6;

                r2 = (ushort)(State.Registers[REG_BP] + (op & 0x3f));
                if (op0 != 0x0d)
                {
                    r1 = Read16(r2);
                }

                break;

            case 0x01: // r, imm6
                State.CycleBudget -= 2;

                r1 = (ushort)(op & 0x3f);
                break;

            case 0x03: // Indirect
                {
                    State.CycleBudget -= (opa == 7 ? 7 : 6);

                    byte lsbits = (byte)(opn & 3);
                    if ((opn & 4) != 0)
                    {
                        switch (lsbits)
                        {
                            case 0: // r, [<ds:>r]
                                r2 = LongRegister(opb);
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                break;

                            case 1: // r, [<ds:>r--]
                                r2 = LongRegister(opb);
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                State.Registers[opb] = (ushort)(State.Registers[opb] - 1);
                                if (State.Registers[opb] == 0xffff)
                                {
                                    State.Registers[REG_SR] -= 0x0400;
                                }

                                break;
                            case 2: // r, [<ds:>r++]
                                r2 = LongRegister(opb);
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                State.Registers[opb] = (ushort)(State.Registers[opb] + 1);
                                if (State.Registers[opb] == 0x0000)
                                {
                                    State.Registers[REG_SR] += 0x0400;
                                }

                                break;
                            case 3: // r, [<ds:>++r]
                                State.Registers[opb] = (ushort)(State.Registers[opb] + 1);
                                if (State.Registers[opb] == 0x0000)
                                {
                                    State.Registers[REG_SR] += 0x0400;
                                }

                                r2 = LongRegister(opb);
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                break;
                        }
                    }
                    else
                    {
                        switch (lsbits)
                        {
                            case 0: // r, [r]
                                r2 = State.Registers[opb];
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                break;
                            case 1: // r, [r--]
                                r2 = State.Registers[opb];
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                State.Registers[opb] = (ushort)(State.Registers[opb] - 1);
                                break;
                            case 2: // r, [r++]
                                r2 = State.Registers[opb];
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                State.Registers[opb] = (ushort)(State.Registers[opb] + 1);
                                break;
                            case 3: // r, [++r]
                                State.Registers[opb] = (ushort)(State.Registers[opb] + 1);
                                r2 = State.Registers[opb];
                                if (op0 != 0x0d)
                                {
                                    r1 = Read16(r2);
                                }

                                break;
                        }
                    }
                    break;
                }

            case 0x04: // 16-bit ops
                switch (opn)
                {
                    case 0x00: // r
                        State.CycleBudget -= (opa == 7 ? 5 : 3);
                        r1 = (ushort)(State.Registers[opb]);
                        break;

                    case 0x01: // imm16
                        State.CycleBudget -= (opa == 7 ? 5 : 4);
                        r0 = (ushort)(State.Registers[opb]);
                        r1 = Read16(ProgramCounter);
                        add_lpc(1);
                        break;

                    case 0x02: // [imm16]
                        State.CycleBudget -= (opa == 7 ? 8 : 7);
                        r0 = (ushort)(State.Registers[opb]);
                        r2 = Read16(ProgramCounter);
                        add_lpc(1);

                        if (op0 != 0x0d)
                        {
                            r1 = Read16(r2);
                        }
                        break;

                    case 0x03: // store [imm16], r
                        State.CycleBudget -= (opa == 7 ? 8 : 7);
                        r1 = r0;
                        r0 = (ushort)(State.Registers[opb]);
                        r2 = Read16(ProgramCounter);
                        add_lpc(1);
                        // additional special case 'if (op1 == 0x04 && opn == 0x03)' write logic below
                        break;

                    default: // Shifted ops
                        {
                            State.CycleBudget -= (opa == 7 ? 5 : 3);
                            uint shift = (State.Registers[opb] << 4) | ShiftContext;
                            if ((shift & 0x80000) != 0)
                            {
                                shift |= 0xf00000;
                            }

                            shift >>= (opn - 3);
                            ShiftContext = shift & 0x0f;
                            r1 = (ushort)(shift >> 4);
                            break;
                        }
                }
                break;

            case 0x05: // More shifted ops
                State.CycleBudget -= (opa == 7 ? 5 : 3);

                if ((opn & 4) != 0) // Shift right
                {
                    uint shift = ((State.Registers[opb] << 4) | ShiftContext) >> (opn - 3);
                    ShiftContext = shift & 0x0f;
                    r1 = (ushort)(shift >> 4);
                }
                else // Shift left
                {
                    uint shift = ((ShiftContext << 16) | State.Registers[opb]) << (opn + 1);
                    ShiftContext = (shift >> 16) & 0x0f;
                    r1 = (ushort)shift;
                }
                break;

            case 0x06: // Rotated ops
                {
                    State.CycleBudget -= (opa == 7 ? 5 : 3);

                    uint shift = (((ShiftContext << 16) | State.Registers[opb]) << 4) | ShiftContext;
                    if ((opn & 4) != 0) // Rotate right
                    {
                        shift >>= (opn - 3);
                        ShiftContext = shift & 0x0f;
                    }
                    else
                    {
                        shift <<= (opn + 1);
                        ShiftContext = (shift >> 20) & 0x0f;
                    }
                    r1 = (ushort)(shift >> 4);
                    break;
                }

            case 0x07: // Direct 6
                State.CycleBudget -= (opa == 7 ? 6 : 5);
                r2 = (uint)(op & 0x3f);
                r1 = Read16(r2);
                break;
        }

        bool write = do_basic_alu_ops(op0, ref lres, r0, r1, r2, opa != 7);

        if (write)
        {
            if (op1 == 0x04 && opn == 0x03) // store [imm16], r
            {
                Write16(r2, lres);
            }
            else
            {
                State.Registers[opa] = (ushort)lres;
            }
        }
    }


    private bool do_basic_alu_ops(ushort op0, ref uint lres, ushort r0, ushort r1, uint r2, bool update_flags)
    {
        switch (op0)
        {
            case 0x00: // Add
                {
                    lres = (uint)(r0 + r1);
                    if (update_flags)
                    {
                        update_nzsc(lres, r0, r1);
                    }

                    break;
                }
            case 0x01: // Add w/ carry
                {
                    uint c = ((State.Registers[REG_SR] & UNSP_C) != 0) ? 1u : 0u;
                    lres = (uint)(r0 + r1 + c);
                    if (update_flags)
                    {
                        update_nzsc(lres, r0, r1);
                    }

                    break;
                }
            case 0x02: // Subtract
                lres = (uint)(r0 + (ushort)(~r1) + 1u);
                if (update_flags)
                {
                    update_nzsc(lres, r0, (ushort)~r1);
                }

                break;
            case 0x03: // Subtract w/ carry
                {
                    uint c = ((State.Registers[REG_SR] & UNSP_C) != 0) ? 1u : 0u;
                    lres = (uint)(r0 + (ushort)(~r1) + c);
                    if (update_flags)
                    {
                        update_nzsc(lres, r0, (ushort)~r1);
                    }

                    break;
                }
            case 0x04: // Compare
                lres = (uint)(r0 + (ushort)(~r1) + 1u);
                if (update_flags)
                {
                    update_nzsc(lres, r0, (ushort)~r1);
                }

                return false;
            case 0x06: // Negate
                lres = (uint)(-r1);
                if (update_flags)
                {
                    update_nz(lres);
                }

                break;
            case 0x08: // XOR
                lres = (uint)(r0 ^ r1);
                if (update_flags)
                {
                    update_nz(lres);
                }

                break;
            case 0x09: // Load
                lres = r1;
                if (update_flags)
                {
                    update_nz(lres);
                }

                break;
            case 0x0a: // OR
                lres = (uint)(r0 | r1);
                if (update_flags)
                {
                    update_nz(lres);
                }

                break;
            case 0x0b: // AND
                lres = (uint)(r0 & r1);
                if (update_flags)
                {
                    update_nz(lres);
                }

                break;
            case 0x0c: // Test
                lres = (uint)(r0 & r1);
                if (update_flags)
                {
                    update_nz(lres);
                }

                return false;
            case 0x0d: // Store
                Write16(r2, r0);
                return false;

            default:
                // pcp87xx 'Elevator Action' explicitly jumps into the middle of an earlier opcode (off-by-one error in the code)
                // It looks like the illegal op should have no meaningful effect so just log rather than fatalerroring

                return false;
        }

        return true;
    }

    // license:GPL-2.0+
    // copyright-holders:Segher Boessenkool, Ryan Holtz, David Haywood
    private void execute_jumps(ushort op)
    {
        ushort op0 = (ushort)((op >> 12) & 15);
        ushort op1 = (ushort)((op >> 6) & 7);
        uint opimm = (uint)(op & 0x3f);

        switch (op0)
        {
            case 0: // JB
                if ((State.Registers[REG_SR] & UNSP_C) == 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 1: // JAE
                if ((State.Registers[REG_SR] & UNSP_C) != 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 2: // JGE
                if ((State.Registers[REG_SR] & UNSP_S) == 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 3: // JL
                if ((State.Registers[REG_SR] & UNSP_S) != 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 4: // JNE
                if ((State.Registers[REG_SR] & UNSP_Z) == 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 5: // JE
                if ((State.Registers[REG_SR] & UNSP_Z) != 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 6: // JPL
                if ((State.Registers[REG_SR] & UNSP_N) == 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 7: // JMI
                if ((State.Registers[REG_SR] & UNSP_N) != 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 8: // JBE
                if ((State.Registers[REG_SR] & (UNSP_Z | UNSP_C)) != UNSP_C) // branch if (!UNSP_Z && !UNSP_C) || UNSP_Z
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 9: // JA
                if ((State.Registers[REG_SR] & (UNSP_Z | UNSP_C)) == UNSP_C) // branch if !UNSP_Z && UNSP_C
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 10: // JLE
                if ((State.Registers[REG_SR] & (UNSP_Z | UNSP_S)) != 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 11: // JG
                if ((State.Registers[REG_SR] & (UNSP_Z | UNSP_S)) == 0)
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 12: // JVC (overflow clear, N == S)
                if (((State.Registers[REG_SR] & UNSP_N) >> UNSP_N_SHIFT) == ((State.Registers[REG_SR] & UNSP_S) >> UNSP_S_SHIFT))
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 13: // JVS (overflow set, N != S) (Wrlshunt uses this)
                if (((State.Registers[REG_SR] & UNSP_N) >> UNSP_N_SHIFT) != ((State.Registers[REG_SR] & UNSP_S) >> UNSP_S_SHIFT))
                {
                    State.CycleBudget -= 4;
                    add_lpc((op1 == 0) ? opimm : (0 - opimm));
                }
                else
                {
                    State.CycleBudget -= 2;
                }
                return;
            case 14: // JMP
                add_lpc((op1 == 0) ? opimm : (0 - opimm));
                State.CycleBudget -= 4;
                return;
            default:
                unimplemented_opcode(op);
                return;
        }
    }

    // license:GPL-2.0+
    // copyright-holders:Segher Boessenkool, Ryan Holtz, David Haywood


    private void execute_exxx_group(ushort op)
    {
        // several exxx opcodes have already been decoded as jumps by the time we get here

        //   Register BITOP  BITOP Rd,Rs             1 1 1 0   r r r 0   0 0 b b   0 r r r
        //   Register BITOP  BITOP Rd,offset         1 1 1 0   r r r 0   0 1 b b   o o o o
        //   Memory BITOP    BITOP [Rd], offset      1 1 1 0   r r r 1   1 0 b b   o o o o
        //   Memory BITOP    BITOP ds:[Rd], offset   1 1 1 0   r r r 1   1 1 b b   o o o o
        //   Memory BITOP    BITOP [Rd], Rs          1 1 1 0   r r r 1   0 0 b b   0 r r r
        //   Memory BITOP    BITOP ds:[Rd], Rs       1 1 1 0   r r r 1   0 1 b b   0 r r r

        if (((op & 0xf1c8) == 0xe000))
        {
            // Register BITOP  BITOP Rd,Rs
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte rs = (byte)((op & 0x0007) >> 0);

            byte offset = (byte)((State.Registers[rs] & 0xf));

            State.Registers[REG_SR] &= ~UNSP_Z;
            State.Registers[REG_SR] |= (Bit(State.Registers[rd], offset) != 0) ? 0 : UNSP_Z;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    State.Registers[rd] = (uint)(State.Registers[rd] | ((1u << offset)));
                    return;

                case 0x02: // clrb
                    State.Registers[rd] = (uint)(State.Registers[rd] & (~(1u << offset)));
                    return;

                case 0x03:
                    State.Registers[rd] ^= (uint)((1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c0) == 0xe040))
        {
            // Register BITOP  BITOP Rd,offset
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte offset = (byte)((op & 0x000f) >> 0);
            State.Registers[REG_SR] &= ~UNSP_Z;
            State.Registers[REG_SR] |= (Bit(State.Registers[rd], offset) != 0) ? 0 : UNSP_Z;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    State.Registers[rd] = (uint)(State.Registers[rd] | ((1u << offset)));
                    return;

                case 0x02: // clrb
                    State.Registers[rd] = (uint)(State.Registers[rd] & (~(1u << offset)));
                    return;

                case 0x03:
                    State.Registers[rd] ^= (uint)((1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c0) == 0xe180))
        {
            // Memory BITOP    BITOP [Rd], offset
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte offset = (byte)((op & 0x000f) >> 0);
            ushort addr = (ushort)(State.Registers[rd]);
            ushort orig = Read16(addr);
            State.Registers[REG_SR] &= ~UNSP_Z;
            State.Registers[REG_SR] |= (Bit(orig, offset) != 0) ? 0 : UNSP_Z;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c0) == 0xe1c0))
        {
            // Memory BITOP    BITOP ds:[Rd], offset
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte offset = (byte)((op & 0x000f) >> 0);
            uint addr = (uint)(State.Registers[rd] | ((uint)get_ds() << 16));
            ushort orig = Read16(addr);
            State.Registers[REG_SR] &= ~UNSP_Z;
            State.Registers[REG_SR] |= (Bit(orig, offset) != 0) ? 0 : UNSP_Z;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c8) == 0xe100))
        {
            // Memory BITOP    BITOP [Rd], Rs
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte rs = (byte)((op & 0x0007) >> 0);
            byte offset = (byte)((State.Registers[rs] & 0xf));
            ushort addr = (ushort)(State.Registers[rd]);
            ushort orig = Read16(addr);
            State.Registers[REG_SR] &= ~UNSP_Z;
            State.Registers[REG_SR] |= (Bit(orig, offset) != 0) ? 0 : UNSP_Z;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1c8) == 0xe140))
        {
            // Memory BITOP    BITOP ds:[Rd], Rs
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte rs = (byte)((op & 0x0007) >> 0);
            byte offset = (byte)((State.Registers[rs] & 0xf));
            uint addr = (uint)(State.Registers[rd] | ((uint)get_ds() << 16));
            ushort orig = Read16(addr);
            State.Registers[REG_SR] &= ~UNSP_Z;
            State.Registers[REG_SR] |= (Bit(orig, offset) != 0) ? 0 : UNSP_Z;

            switch (bitop)
            {
                case 0x00: // tstb
                    return;

                case 0x01: // setb
                    Write16(addr, orig | (1u << offset));
                    return;

                case 0x02: // clrb
                    Write16(addr, orig & ~(1u << offset));
                    return;

                case 0x03:
                    Write16(addr, orig ^ (1u << offset));
                    return;
            }
            return;
        }
        else if (((op & 0xf1f8) == 0xe008))
        {
            // MUL operations
            // MUL      1 1 1 0*  r r r S*  0 0 0 0   1 r r r     (* = sign bit, fixed here)

            // only valid if S is 1, otherwise falls through to shifter

            // MUL uu (unsigned * unsigned)
            uint lres = 0;
            ushort opa = (ushort)((op >> 9) & 7);
            ushort opb = (ushort)(op & 7);

            State.CycleBudget -= 12; // unknown

            lres = State.Registers[opa] * State.Registers[opb];
            State.Registers[REG_R4] = lres >> 16;
            State.Registers[REG_R3] = (ushort)lres;

            return;
        }
        else if (((op & 0xf180) == 0xe080))
        {
            // MULS     1 1 1 0*  r r r S*  1 s s s   s r r r    (* = sign bit, fixed here)


            unimplemented_opcode(op);
            return;
        }
        else if (((op & 0xf188) == 0xe108))
        {
            // 16 bit Shift    1 1 1 0   r r r 1   0 l l l   1 r r r
            byte rd = (byte)((op & 0x0e00) >> 9);
            byte shift = (byte)((op & 0x0070) >> 4);
            byte rs = (byte)((op & 0x0007) >> 0);

            switch (shift)
            {
                case 0x00: // jak_smwm train movement
                    {

                        short rdval = (short)((ushort)State.Registers[rd]);
                        int shiftCount = (int)((State.Registers[rs] & 0x1f));
                        uint res;
                        res = (uint)(rdval >> shiftCount);

                        State.Registers[rd] = res;
                        return;
                    }

                case 0x01: // jak_car2 on starting a game, myac220 'piggy golf' ball movement
                    {


                        int rdval = (int)(State.Registers[rd] << 16);
                        int shiftCount = (int)((State.Registers[rs] & 0x1f));
                        uint res = (uint)(rdval >> shiftCount);
                        State.Registers[REG_R3] |= (ushort)res;
                        State.Registers[REG_R4] = (ushort)(res >> 16);

                        return;
                    }

                case 0x02:
                    {

                        uint rdval = (ushort)(State.Registers[rd]);
                        int shiftCount = (int)((State.Registers[rs] & 0x1f));
                        uint res = (ushort)(rdval << shiftCount);

                        State.Registers[rd] = res;
                        return;
                    }

                case 0x03:
                    {
                        // wrlshunt uses this


                        uint rdval = (ushort)State.Registers[rd];
                        int shiftCount = (int)((State.Registers[rs] & 0x1f));
                        uint res = rdval << shiftCount;
                        State.Registers[REG_R3] = (ushort)res;
                        State.Registers[REG_R4] |= (ushort)(res >> 16);

                        return;
                    }

                case 0x04:
                    {
                        // smartfp loops increasing shift by 4 up to values of 28


                        uint rdval = (ushort)(State.Registers[rd]);
                        int shiftCount = (int)((State.Registers[rs] & 0x1f));
                        uint res = (ushort)(rdval >> shiftCount);

                        State.Registers[rd] = res;
                        return;
                    }

                case 0x05:
                    {

                        uint rdval = State.Registers[rd] << 16;
                        int shiftCount = (int)((State.Registers[rs] & 0x1f));
                        uint res = rdval >> shiftCount;
                        State.Registers[REG_R3] |= (ushort)res;
                        State.Registers[REG_R4] = (ushort)(res >> 16);

                        return;
                    }

                case 0x06:
                case 0x07:
                {
                    unimplemented_opcode(op);
                    return;
                }
            }
        }


        unimplemented_opcode(op);
    }

    // license:GPL-2.0+
    // copyright-holders:Segher Boessenkool, Ryan Holtz, David Haywood

    // TODO: the call conventions and general use of 'do_basic_alu_ops' from unsp_other.cpp could be cleaned up
    // at the moment things like the 'Store' opcode make things more complex than they need to be, and require
    // the passing of a store address each time, they make the regular use of the code a little awkward too tho.

    private void execute_extended_group(ushort op)
    {
        ushort ximm = Read16(ProgramCounter);
        add_lpc(1);

        switch ((ximm & 0x01f0) >> 4)
        {
            case 0x00:
            case 0x10:
                {
                    // Ext Register
                    // Ra = Ra op Rb
                    // A  = B  op C
                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort b = (ushort)(State.Registers[ra]);
                    ushort c = (ushort)(State.Registers[rb]);
                    uint lres = 0;
                    uint storeaddr = b; // dest address for STORE

                    bool write = do_basic_alu_ops(aluop, ref lres, b, c, storeaddr, (ra != 7));

                    if (write)
                    {
                        // a = Ra
                        State.Registers[ra] = (ushort)lres;
                    }

                    return;
                }
            case 0x02:
                {
                    // Ext Push/Pop
                    if ((ximm & 0x8000) != 0)
                    {
                        byte rb = (byte)((ximm & 0x000f) >> 0);
                        byte size = (byte)((ximm & 0x7000) >> 12);
                        byte rx = (byte)((ximm & 0x0e00) >> 9);

                        if (size == 0)
                        {
                            size = 8;
                        }

                        while (size-- != 0)
                        {
                            Push(State.Registers[((rx--) & 7) + 8], ref State.Registers[rb]);
                        }
                        return;
                    }
                    else
                    {
                        byte rb = (byte)((ximm & 0x000f) >> 0);
                        byte size = (byte)((ximm & 0x7000) >> 12);
                        byte rx = (byte)((ximm & 0x0e00) >> 9);

                        if (size == 0)
                        {
                            size = 8;
                        }

                        while (size-- != 0)
                        {
                            State.Registers[((++rx) & 7) + 8] = Pop(ref State.Registers[rb]);
                        }
                        return;
                    }
                }
            case 0x04:
            case 0x14:
                {
                    ushort imm16_2 = Read16(ProgramCounter);
                    add_lpc(1);

                    // Ra = Rb op IMM16
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));


                    ushort b = (ushort)(State.Registers[rb]);
                    uint lres = 0;
                    uint storeaddr = 0;// State.Registers[ra]; // dest address for STORE (invalid anyway?)

                    if (aluop == 0xd)
                    {
                        // store is invalid?
                        unimplemented_opcode(op, ximm, imm16_2);
                    }

                    bool write = do_basic_alu_ops(aluop, ref lres, b, imm16_2, storeaddr, (ra != 7));

                    if (write)
                    {
                        // a = Ra
                        State.Registers[ra] = (ushort)lres;
                    }

                    return;
                }

            case 0x06:
            case 0x16:
                {
                    ushort imm16_2 = Read16(ProgramCounter);
                    add_lpc(1);

                    // Ra = Rb op [A16]
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort b = (ushort)(State.Registers[rb]);
                    ushort c = Read16(imm16_2);
                    uint storeaddr = imm16_2; // dest address for STORE
                    uint lres = 0;

                    bool write = do_basic_alu_ops(aluop, ref lres, b, c, storeaddr, (ra != 7));

                    if (write)
                    {
                        // a = Ra
                        State.Registers[ra] = (ushort)lres;
                    }

                    return;
                }

            case 0x07:
            case 0x17:
                {
                    ushort imm16_2 = Read16(ProgramCounter);
                    add_lpc(1);

                    //[A16] = Ra op Rb
                    // A    = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rb = (byte)((ximm & 0x000f) >> 0);
                    byte ra = (byte)((ximm & 0x0e00) >> 9);
                    ra = (byte)(ra | ((ximm & 0x0100) >> 5));

                    ushort a = imm16_2;
                    ushort b = (ushort)(State.Registers[ra]);
                    ushort c = (ushort)(State.Registers[rb]);
                    uint lres = 0;
                    uint r2 = a;

                    bool write = do_basic_alu_ops(aluop, ref lres, b, c, r2, true);

                    if (write)
                    {
                        Write16(imm16_2, lres);
                    }

                    return;
                }

            case 0x08:
            case 0x09: // Ext Indirect, Rx = Rx op [Ry@]
            case 0x0a:
            case 0x0b: // Ext Indirect, Rx = Rx op ds:[Ry@]
                {
                    ushort r0 = 0;
                    ushort r1 = 0;
                    uint r2 = 0;
                    uint lres = 0;

                    ushort aluop = (ushort)((ximm & 0xf000) >> 12);
                    byte ry = (byte)((ximm & 0x0007) + 8);
                    byte rx = (byte)(((ximm & 0x0e00) >> 9) + 8);
                    byte use_ds = (byte)(Bit(ximm, 5));
                    byte form = (byte)((ximm & 0x0018) >> 3);

                    r0 = (ushort)(State.Registers[rx]);

                    switch (form)
                    {
                        case 0x0: // Rx, [<ds:>Ry]
                            r2 = (use_ds != 0) ? LongRegister(ry) : State.Registers[ry];
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            break;
                        case 0x1: // Rx, [<ds:>Ry--]
                            r2 = (use_ds != 0) ? LongRegister(ry) : State.Registers[ry];
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            State.Registers[ry] = (ushort)(State.Registers[ry] - 1);
                            if (State.Registers[ry] == 0xffff && use_ds != 0)
                            {
                                State.Registers[REG_SR] -= 0x0400;
                            }

                            break;
                        case 0x2: // Rx, [<ds:>Ry++]
                            r2 = (use_ds != 0) ? LongRegister(ry) : State.Registers[ry];
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            State.Registers[ry] = (ushort)(State.Registers[ry] + 1);
                            if (State.Registers[ry] == 0x0000 && use_ds != 0)
                            {
                                State.Registers[REG_SR] += 0x0400;
                            }

                            break;
                        case 0x3: // Rx, [<ds:>++Ry]
                            State.Registers[ry] = (ushort)(State.Registers[ry] + 1);
                            if (State.Registers[ry] == 0x0000 && use_ds != 0)
                            {
                                State.Registers[REG_SR] += 0x0400;
                            }

                            r2 = (use_ds != 0) ? LongRegister(ry) : State.Registers[ry];
                            if (aluop != 0x0d)
                            {
                                r1 = Read16(r2);
                            }

                            break;
                    }

                    if (do_basic_alu_ops(aluop, ref lres, r0, r1, r2, (aluop != 7) ? true : false))
                    {
                        State.Registers[rx] = (ushort)lres;
                    }

                    return;
                }
            case 0x18:
            case 0x19:
            case 0x1a:
            case 0x1b:
                {
                    // Ext IM6
                    // Rx = Rx op IM6
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rx = (byte)((ximm & 0x0e00) >> 9);
                    byte imm6 = (byte)((ximm & 0x003f) >> 0);

                    ushort b = (ushort)(State.Registers[rx + 8]);
                    ushort c = imm6;

                    uint storeaddr = 0; // dest address for STORE
                    uint lres = 0;

                    if (aluop == 0xd)
                    {
                        // store is invalid?
                        unimplemented_opcode(op, ximm);
                    }

                    bool write = do_basic_alu_ops(aluop, ref lres, b, c, storeaddr, true);

                    if (write)
                    {
                        // A = Rx
                        State.Registers[rx + 8] = (ushort)lres;
                    }

                    return;
                }

            case 0x0c:
            case 0x0d:
            case 0x0e:
            case 0x0f:
                {
                    // Ext Base+Disp6
                    // Rx = Rx op [BP+IM6]
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rx = (byte)((ximm & 0x0e00) >> 9);
                    byte imm6 = (byte)((ximm & 0x003f) >> 0);

                    uint addr = (ushort)(State.Registers[REG_BP] + (imm6 & 0x3f));

                    ushort b = (ushort)(State.Registers[rx + 8]);
                    ushort c = Read16(addr);

                    uint storeaddr = addr; // dest address for STORE
                    uint lres = 0;

                    bool write = do_basic_alu_ops(aluop, ref lres, b, c, storeaddr, true);

                    if (write)
                    {
                        // A = Rx
                        State.Registers[rx + 8] = (ushort)lres;
                    }

                    return;
                }

            case 0x1c:
            case 0x1d:
            case 0x1e:
            case 0x1f:
                {
                    // Ext A6
                    // Rx = Rx op [A6]
                    // A  = B  op C

                    byte aluop = (byte)((ximm & 0xf000) >> 12);
                    byte rx = (byte)((ximm & 0x0e00) >> 9);
                    byte a6 = (byte)((ximm & 0x003f) >> 0);

                    ushort b = (ushort)(State.Registers[rx + 8]);
                    ushort c = Read16(a6);

                    uint storeaddr = a6; // dest address for STORE
                    uint lres = 0;

                    bool write = do_basic_alu_ops(aluop, ref lres, b, c, storeaddr, true);

                    if (write)
                    {
                        // A = Rx
                        State.Registers[rx + 8] = (ushort)lres;
                    }

                    return;
                }
        }

        // illegal?
        unimplemented_opcode(op, ximm);
        return;
    }

    // license:GPL-2.0+
    // copyright-holders:Segher Boessenkool, Ryan Holtz, David Haywood

    private void execute_fxxx_000_group(ushort op)
    {
        //                          |   | |
        // DS16     1 1 1 1   1 1 1 0   0 0 i i   i i i i
        // DS Reg   1 1 1 1   - - - 0   0 0 1 0   w r r r
        // FR Reg   1 1 1 1   - - - 0   0 0 1 1   w r r r

        // FR = 'inner flag register' on ISA1.2+
        // does this mean 1.2+ do not store the registers in the upper bits of SR, or is this something else?
        // smartfp IRQ4 reads this and puts in on the stack

        if (((op & 0xffc0) == 0xfe00) && m_iso >= 12)
        {
            // ds = imm6
            set_ds((ushort)(op & 0x003f));
            return;
        }

        if (((op & 0xf1f8) == 0xf020) && m_iso >= 12)
        {
            // rx = ds
            State.Registers[op & 0x7] = get_ds();
            return;
        }

        if (((op & 0xf1f8) == 0xf028) && m_iso >= 12)
        {
            // ds = rx
            set_ds((ushort)State.Registers[op & 0x7]);
            return;
        }

        if (((op & 0xf1f8) == 0xf030) && m_iso >= 12)
        {
            State.Registers[op & 0x7] = get_fr();
            return;
        }

        if (((op & 0xf1f8) == 0xf038) && m_iso >= 12)
        {
            set_fr((ushort)State.Registers[op & 0x7]);
            return;
        }

        // everything else falls through to the multiply

        // MUL us ( signed * unsigned )
        // MUL      1 1 1 1*  r r r 0*  0 0 0 0   1 r r r     (** = sign bits, fixed here)

        ushort opa = (ushort)((op >> 9) & 7);
        ushort opb = (ushort)(op & 7);
        State.CycleBudget -= 12;

        uint lres = State.Registers[opa] * State.Registers[opb];
        if ((State.Registers[opb] & 0x8000) != 0)
        {
            lres -= State.Registers[opa] << 16;
        }
        State.Registers[REG_R4] = lres >> 16;
        State.Registers[REG_R3] = (ushort)lres;

        return;
    }

    private void execute_fxxx_001_group(ushort op)
    {
        //                             |   | |
        // CALL16      1 1 1 1   - - 0 0   0 1 a a   a a a a   (+imm16)

        if ((op & 0xf3c0) == 0xf040)
        {
            State.CycleBudget -= 9;
            ushort r1 = Read16(ProgramCounter);
            add_lpc(1);
            Push(State.Registers[REG_PC], ref State.Registers[REG_SP]);
            Push(State.Registers[REG_SR], ref State.Registers[REG_SP]);
            State.Registers[REG_PC] = r1;
            State.Registers[REG_SR] &= 0xffc0;
            State.Registers[REG_SR] = (uint)(State.Registers[REG_SR] | (uint)(op & 0x3f));
            return;
        }
        // MEM bitop   1 1 1 1   - D 1 0   0 1 b b   o o o o   (+imm16)   ( BITOP {ds:}[A16],offset )
        else if (((op & 0xf3c0) == 0xf240) && m_iso >= 20)
        {
            byte bitop = (byte)((op & 0x0030) >> 4);
            byte offset = (byte)((op & 0x000f) >> 0);
            byte d = (byte)((op & 0x0400) >> 10);
            ushort imm16 = Read16(ProgramCounter);
            add_lpc(1);

            if ((d) != 0)
            {
                uint addr = (uint)(imm16 | ((uint)get_ds() << 16));
                ushort orig = Read16(addr);

                // manual seems to indicate that the zero flag always gets changed based on original value
                // even for opcodes other than tstb
                State.Registers[REG_SR] &= ~UNSP_Z;
                State.Registers[REG_SR] |= (Bit(orig, offset) != 0) ? 0 : UNSP_Z;

                switch (bitop)
                {
                    case 0x0: // tstb
                        {
                            // handled above
                            break;
                        }
                    case 0x1: // setb    (bkrankp uses this)
                        {
                            Write16(addr, orig | (1u << offset));
                            break;
                        }
                    case 0x2: // clrb
                        {
                            Write16(addr, orig & ~(1u << offset));
                            break;
                        }

                    case 0x3: // invb
                        {
                            Write16(addr, orig ^ (1u << offset));
                            break;
                        }
                }
            }
            else
            {
                ushort orig = Read16(imm16);

                // manual seems to indicate that the zero flag always gets changed based on original value
                // even for opcodes other than tstb
                State.Registers[REG_SR] &= ~UNSP_Z;
                State.Registers[REG_SR] |= (Bit(orig, offset) != 0) ? 0 : UNSP_Z;

                switch (bitop)
                {
                    case 0x0: // tstb
                        {
                            // handled above
                            break;
                        }
                    case 0x1: // setb    (bkrankp uses this)
                        {
                            Write16(imm16, orig | (1u << offset));
                            break;
                        }
                    case 0x2: // clrb
                        {
                            Write16(imm16, orig & ~(1u << offset));
                            break;
                        }

                    case 0x3: // invb
                        {
                            Write16(imm16, orig ^ (1u << offset));
                            break;
                        }
                }
            }

            return;
        }


        unimplemented_opcode(op);
        return;
    }

    private void execute_fxxx_010_group(ushort op)
    {
        //                         |   | |
        // JMPF    1 1 1 1   1 1 1 0   1 0 a a   a a a a    (+imm16)

        if ((op & 0xffc0) == 0xfe80) // apparently 1.2 and above, but jak_capb needs it and otherwise seems 1.0 / 1.1?
        {
            State.CycleBudget -= 5;
            State.Registers[REG_PC] = Read16(ProgramCounter);
            State.Registers[REG_SR] &= 0xffc0;
            State.Registers[REG_SR] = (uint)(State.Registers[REG_SR] | (uint)(op & 0x3f));
            return;
        }

        // signed * unsigned  (size 16,1,2,3,4,5,6,7)
        // MULS    1 1 1 1*  r r r 0*  1 0*s s   s r r r    (1* = sign bit, 0* = sign bit 0* = upper size bit)

        // MULS us with upper size bit not set

        unimplemented_opcode(op);
    }

    private void execute_fxxx_011_group(ushort op)
    {
        //                         |   | |
        // JMPR    1 1 1 1   1 1 1 0   1 1 - -   - - - -
        if (((op & 0xffc0) == 0xfec0) && m_iso >= 12)
        {
            State.CycleBudget -= 5;
            State.Registers[REG_PC] = State.Registers[REG_R3];
            State.Registers[REG_SR] &= 0xffc0;
            State.Registers[REG_SR] |= State.Registers[REG_R4] & 0x3f;
            return;
        }

        // signed * unsigned  (size 8,9,10,11,12,13,14,15)
        // MULS    1 1 1 1*  r r r 0*  1 1*s s   s r r r    (1* = sign bit, 0* = sign bit 1* = upper size bit)

        // MULS us with upper size bit set

        unimplemented_opcode(op);
    }

    private void execute_fxxx_100_group(ushort op)
    {
        //                          |   | |
        // signed * signed
        // MUL      1 1 1 1*  r r r 1*  0 0 0 0   1 r r r     (** = sign bits, fixed here)

        if ((op & 0xf1f8) == 0xf108)
        {
            ushort opa = (ushort)((op >> 9) & 7);
            ushort opb = (ushort)(op & 7);

            State.CycleBudget -= 12;
            uint lres = State.Registers[opa] * State.Registers[opb];
            if ((State.Registers[opb] & 0x8000) != 0)
            {
                lres -= State.Registers[opa] << 16;
            }
            if ((State.Registers[opa] & 0x8000) != 0)
            {
                lres -= State.Registers[opb] << 16;
            }
            State.Registers[REG_R4] = lres >> 16;
            State.Registers[REG_R3] = (ushort)lres;

            return;
        }


        unimplemented_opcode(op);
    }

    private void execute_divq(ushort op)
    {
        // The native division step uses register state rather than the opcode argument.
        if (State.DivisionBit == uint.MaxValue)
        {
            State.DivisionBit = 15;
            State.DivisionDividend = (State.Registers[REG_R4] << 16) | State.Registers[REG_R3];
            State.DivisionDivisor = State.Registers[REG_R2];
            State.DivisionAccumulator = 0;
        }
        State.Aq = Bit(State.DivisionAccumulator, 31);
        if ((State.Aq) != 0)
        {
            State.DivisionAccumulator += State.DivisionAccumulator + Bit(State.DivisionDividend, 15) + State.DivisionDivisor;
        }
        else
        {
            State.DivisionAccumulator += State.DivisionAccumulator + Bit(State.DivisionDividend, 15) - State.DivisionDivisor;
        }
        State.DivisionDividend <<= 1;
        State.DivisionDividend++;
        State.DivisionDividend ^= Bit(State.DivisionAccumulator, 31);
        State.Registers[REG_R3] = (ushort)State.DivisionDividend;
        State.DivisionBit--;
    }

    private void execute_fxxx_101_group(ushort op)
    {
        // FIR_MOV   1 1 1 1   - - - 1   0 1 0 0   0 1 0 f
        // Fraction  1 1 1 1   - - - 1   0 1 0 0   0 1 1 f
        // SECBANK   1 1 1 1   - - - 1   0 1 0 0   1 0 1 S
        // NESTMODE  1 1 1 1   - - - 1   0 1 0 0   1 1 N 1
        // CALLR     1 1 1 1   - - - 1   0 1 1 -   - 0 0 1
        // DIVS      1 1 1 1   - - - 1   0 1 1 -   - 0 1 0
        // DIVQ      1 1 1 1   - - - 1   0 1 1 -   - 0 1 1
        // EXP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 0

        State.CycleBudget -= 1; // Unknown count

        switch (op)
        {
            case 0xf146:
            case 0xf346:
            case 0xf546:
            case 0xf746:
            case 0xf946:
            case 0xfb46:
            case 0xfd46:
            case 0xff46:
                State.Fraction = 0;
                return;

            case 0xf147:
            case 0xf347:
            case 0xf547:
            case 0xf747:
            case 0xf947:
            case 0xfb47:
            case 0xfd47:
            case 0xff47:
                State.Fraction = 1;
                return;

            case 0xf14a:
            case 0xf34a:
            case 0xf54a:
            case 0xf74a:
            case 0xf94a:
            case 0xfb4a:
            case 0xfd4a:
            case 0xff4a:
                if ((State.Bank) != 0)
                {
                    (State.Registers[REG_R1], State.SecondaryBank[REG_SR1]) = (State.SecondaryBank[REG_SR1], State.Registers[REG_R1]);
                    (State.Registers[REG_R2], State.SecondaryBank[REG_SR2]) = (State.SecondaryBank[REG_SR2], State.Registers[REG_R2]);
                    (State.Registers[REG_R3], State.SecondaryBank[REG_SR3]) = (State.SecondaryBank[REG_SR3], State.Registers[REG_R3]);
                    (State.Registers[REG_R4], State.SecondaryBank[REG_SR4]) = (State.SecondaryBank[REG_SR4], State.Registers[REG_R4]);
                }
                State.Bank = 0;
                return;

            case 0xf14b:
            case 0xf34b:
            case 0xf54b:
            case 0xf74b:
            case 0xf94b:
            case 0xfb4b:
            case 0xfd4b:
            case 0xff4b:
                if (State.Bank == 0)
                {
                    (State.Registers[REG_R1], State.SecondaryBank[REG_SR1]) = (State.SecondaryBank[REG_SR1], State.Registers[REG_R1]);
                    (State.Registers[REG_R2], State.SecondaryBank[REG_SR2]) = (State.SecondaryBank[REG_SR2], State.Registers[REG_R2]);
                    (State.Registers[REG_R3], State.SecondaryBank[REG_SR3]) = (State.SecondaryBank[REG_SR3], State.Registers[REG_R3]);
                    (State.Registers[REG_R4], State.SecondaryBank[REG_SR4]) = (State.SecondaryBank[REG_SR4], State.Registers[REG_R4]);
                }
                State.Bank = 1;
                return;

            case 0xf14d:
            case 0xf34d:
            case 0xf54d:
            case 0xf74d:
            case 0xf94d:
            case 0xfb4d:
            case 0xfd4d:
            case 0xff4d:
                State.NestedInterrupts = 0;
                return;

            case 0xf14f:
            case 0xf34f:
            case 0xf54f:
            case 0xf74f:
            case 0xf94f:
            case 0xfb4f:
            case 0xfd4f:
            case 0xff4f:
                State.NestedInterrupts = 1;
                return;

            case 0xf144:
            case 0xf344:
            case 0xf544:
            case 0xf744:
            case 0xf944:
            case 0xfb44:
            case 0xfd44:
            case 0xff44:
                State.FirMove = 1;
                return;

            case 0xf145:
            case 0xf345:
            case 0xf545:
            case 0xf745:
            case 0xf945:
            case 0xfb45:
            case 0xfd45:
            case 0xff45:
                State.FirMove = 0;
                return;

            case 0xf161:
            case 0xf361:
            case 0xf561:
            case 0xf761:
            case 0xf961:
            case 0xfb61:
            case 0xfd61:
            case 0xff61:
            case 0xf169:
            case 0xf369:
            case 0xf569:
            case 0xf769:
            case 0xf969:
            case 0xfb69:
            case 0xfd69:
            case 0xff69:
            case 0xf171:
            case 0xf371:
            case 0xf571:
            case 0xf771:
            case 0xf971:
            case 0xfb71:
            case 0xfd71:
            case 0xff71:
            case 0xf179:
            case 0xf379:
            case 0xf579:
            case 0xf779:
            case 0xf979:
            case 0xfb79:
            case 0xfd79:
            case 0xff79:
                {
                    uint addr = State.Registers[REG_R3] | ((State.Registers[REG_R4] & 0x3f) << 16);
                    Push(State.Registers[REG_PC], ref State.Registers[REG_SP]);
                    Push(State.Registers[REG_SR], ref State.Registers[REG_SP]);
                    State.Registers[REG_PC] = addr & 0x0000ffff;
                    State.Registers[REG_SR] &= 0xffc0;
                    State.Registers[REG_SR] |= ((addr & 0x003f0000) >> 16);
                    return;
                }

            case 0xf162:
            case 0xf362:
            case 0xf562:
            case 0xf762:
            case 0xf962:
            case 0xfb62:
            case 0xfd62:
            case 0xff62:
            case 0xf16a:
            case 0xf36a:
            case 0xf56a:
            case 0xf76a:
            case 0xf96a:
            case 0xfb6a:
            case 0xfd6a:
            case 0xff6a:
            case 0xf172:
            case 0xf372:
            case 0xf572:
            case 0xf772:
            case 0xf972:
            case 0xfb72:
            case 0xfd72:
            case 0xff72:
            case 0xf17a:
            case 0xf37a:
            case 0xf57a:
            case 0xf77a:
            case 0xf97a:
            case 0xfb7a:
            case 0xfd7a:
            case 0xff7a:

                unimplemented_opcode(op);
                return;

            case 0xf163:
            case 0xf363:
            case 0xf563:
            case 0xf763:
            case 0xf963:
            case 0xfb63:
            case 0xfd63:
            case 0xff63:
            case 0xf16b:
            case 0xf36b:
            case 0xf56b:
            case 0xf76b:
            case 0xf96b:
            case 0xfb6b:
            case 0xfd6b:
            case 0xff6b:
            case 0xf173:
            case 0xf373:
            case 0xf573:
            case 0xf773:
            case 0xf973:
            case 0xfb73:
            case 0xfd73:
            case 0xff73:
            case 0xf17b:
            case 0xf37b:
            case 0xf57b:
            case 0xf77b:
            case 0xf97b:
            case 0xfb7b:
            case 0xfd7b:
            case 0xff7b:
                execute_divq(op);
                return;

            case 0xf164:
            case 0xf364:
            case 0xf564:
            case 0xf764:
            case 0xf964:
            case 0xfb64:
            case 0xfd64:
            case 0xff64:
            case 0xf16c:
            case 0xf36c:
            case 0xf56c:
            case 0xf76c:
            case 0xf96c:
            case 0xfb6c:
            case 0xfd6c:
            case 0xff6c:
            case 0xf174:
            case 0xf374:
            case 0xf574:
            case 0xf774:
            case 0xf974:
            case 0xfb74:
            case 0xfd74:
            case 0xff74:
            case 0xf17c:
            case 0xf37c:
            case 0xf57c:
            case 0xf77c:
            case 0xf97c:
            case 0xfb7c:
            case 0xfd7c:
            case 0xff7c:
                {
                    ushort r4 = (ushort)(State.Registers[REG_R4]);

                    if ((r4 & 0x8000) != 0)
                    {
                        State.Registers[REG_R2] = (uint)((BitOperations.LeadingZeroCount((uint)(ushort)~r4) - 16) - 1);
                    }
                    else
                    {
                        State.Registers[REG_R2] = (uint)((BitOperations.LeadingZeroCount((uint)r4) - 16) - 1);
                    }

                    return;
                }

            default:
                {
                    execute_fxxx_101_base(op);
                    return;
                }
        }
    }


    private void execute_fxxx_101_base(ushort op)
    {
        //                           |   | |
        // INT SET   1 1 1 1   - - - 1   0 1 0 0   0 0 F I
        // BREAK     1 1 1 1   - - - 1   0 1 1 -   - 0 0 0
        // NOP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 1

        // IRQ       1 1 1 1   - - - 1   0 1 0 0   1 0 0 I
        // FIRQ      1 1 1 1   - - - 1   0 1 0 0   1 1 F 0

        State.CycleBudget -= 2;

        switch (op)
        {
            case 0xf140:
            case 0xf340:
            case 0xf540:
            case 0xf740:
            case 0xf940:
            case 0xfb40:
            case 0xfd40:
            case 0xff40:
                State.EnableIrq = 0;
                State.EnableFiq = 0;
                return;

            case 0xf141:
            case 0xf341:
            case 0xf541:
            case 0xf741:
            case 0xf941:
            case 0xfb41:
            case 0xfd41:
            case 0xff41:
                State.EnableIrq = 1;
                State.EnableFiq = 0;
                return;

            case 0xf142:
            case 0xf342:
            case 0xf542:
            case 0xf742:
            case 0xf942:
            case 0xfb42:
            case 0xfd42:
            case 0xff42:
                State.EnableIrq = 0;
                State.EnableFiq = 1;
                return;

            case 0xf143:
            case 0xf343:
            case 0xf543:
            case 0xf743:
            case 0xf943:
            case 0xfb43:
            case 0xfd43:
            case 0xff43:
                State.EnableIrq = 1;
                State.EnableFiq = 1;
                return;

            case 0xf144:
            case 0xf344:
            case 0xf544:
            case 0xf744:
            case 0xf944:
            case 0xfb44:
            case 0xfd44:
            case 0xff44:
                State.FirMove = 1;
                return;

            case 0xf145:
            case 0xf345:
            case 0xf545:
            case 0xf745:
            case 0xf945:
            case 0xfb45:
            case 0xfd45:
            case 0xff45:
                State.FirMove = 0;
                return;

            case 0xf160:
            case 0xf360:
            case 0xf560:
            case 0xf760:
            case 0xf960:
            case 0xfb60:
            case 0xfd60:
            case 0xff60:
            case 0xf168:
            case 0xf368:
            case 0xf568:
            case 0xf768:
            case 0xf968:
            case 0xfb68:
            case 0xfd68:
            case 0xff68:
            case 0xf170:
            case 0xf370:
            case 0xf570:
            case 0xf770:
            case 0xf970:
            case 0xfb70:
            case 0xfd70:
            case 0xff70:
            case 0xf178:
            case 0xf378:
            case 0xf578:
            case 0xf778:
            case 0xf978:
            case 0xfb78:
            case 0xfd78:
            case 0xff78:
                // break (call vector fff5?)
                unimplemented_opcode(op);
                return;

            case 0xf165:
            case 0xf365:
            case 0xf565:
            case 0xf765:
            case 0xf965:
            case 0xfb65:
            case 0xfd65:
            case 0xff65:
            case 0xf16d:
            case 0xf36d:
            case 0xf56d:
            case 0xf76d:
            case 0xf96d:
            case 0xfb6d:
            case 0xfd6d:
            case 0xff6d:
            case 0xf175:
            case 0xf375:
            case 0xf575:
            case 0xf775:
            case 0xf975:
            case 0xfb75:
            case 0xfd75:
            case 0xff75:
            case 0xf17d:
            case 0xf37d:
            case 0xf57d:
            case 0xf77d:
            case 0xf97d:
            case 0xfb7d:
            case 0xfd7d:
            case 0xff7d:
                // nothing
                return;

            // these are in code that otherwise seems like ISA1.0 / 1.1 (jak_disf for example) but spec says it's only in ISA 1.2?
            case 0xf148:
            case 0xf348:
            case 0xf548:
            case 0xf748:
            case 0xf948:
            case 0xfb48:
            case 0xfd48:
            case 0xff48:
                State.EnableIrq = 0;
                return;

            case 0xf149:
            case 0xf349:
            case 0xf549:
            case 0xf749:
            case 0xf949:
            case 0xfb49:
            case 0xfd49:
            case 0xff49:
                State.EnableIrq = 1;
                return;

            case 0xf14c:
            case 0xf34c:
            case 0xf54c:
            case 0xf74c:
            case 0xf94c:
            case 0xfb4c:
            case 0xfd4c:
            case 0xff4c:
                State.EnableFiq = 0;
                return;

            case 0xf14e:
            case 0xf34e:
            case 0xf54e:
            case 0xf74e:
            case 0xf94e:
            case 0xfb4e:
            case 0xfd4e:
            case 0xff4e:
                State.EnableFiq = 1;
                return;

            default:
                unimplemented_opcode(op);
                return;
        }
    }

    private void execute_fxxx_110_group(ushort op)
    {
        //uint len = 1;

        // some sources say this is FFc0, but smartfp clearly uses ff80
        // EXTOP   1 1 1 1   1 1 1 1   1 0 0 0   0 0 0 0    (+16 bit imm)
        if ((op == 0xff80) && m_iso >= 20)
        {
            {
                execute_extended_group(op);
                return;
            }
        }

        //                         |   | |
        // signed * signed  (size 16,1,2,3,4,5,6,7)
        // MULS    1 1 1 1*  r r r 1*  1 0*s s   s r r r    (1* = sign bit, 1* = sign bit 0* = upper size bit)

        // MULS ss with upper size bit not set
        ushort size = (ushort)((((op >> 3) & 7) != 0) ? ((op >> 3) & 7) : 16);
        ushort rd = (ushort)((op >> 9) & 7);
        ushort rs = (ushort)(op & 7);
        execute_muls_ss(rd, rs, size);
    }

    private void execute_muls_ss(ushort rd, ushort rs, ushort size)
    {
        uint rdv = State.Registers[rd];
        uint rsv = State.Registers[rs];
        long lres = 0;
        ushort[] values = new ushort[16];
        for (ushort i = 0; i < size; i++)
        {
            values[i] = Read16(rdv + i);
            ushort rhs = Read16(rsv + i);
            uint tres = (uint)(values[i] * rhs);
            if ((values[i] & 0x8000) != 0)
            {
                tres -= (uint)(rhs << 16);
            }
            if ((rhs & 0x8000) != 0)
            {
                tres -= (uint)(values[i] << 16);
            }
            lres += (long)(int)tres;
        }
        ShiftContext = 0;
        if ((State.FirMove) != 0)
        {
            for (ushort i = (ushort)(size - 1); i > 0; i--)
            {
                Write16(rdv + i, values[i - 1]);
            }
        }
        State.Registers[rd] += size;
        State.Registers[rs] += size;
        State.Registers[REG_R4] = (ushort)(lres >> 16);
        State.Registers[REG_R3] = (ushort)lres;
    }

    private void execute_fxxx_111_group(ushort op)
    {
        //uint len = 1;
        //                         |   | |


        // signed * signed  (size 8,9,10,11,12,13,14,15)
        // MULS    1 1 1 1*  r r r 1*  1 1*s s   s r r r    (1* = sign bit, 1* = sign bit 1* = upper size bit)

        // MULS ss with upper size bit set.
        ushort rd = (ushort)((op >> 9) & 7);
        ushort rs = (ushort)(op & 7);
        execute_muls_ss(rd, rs, (ushort)(((op >> 3) & 7) + 8));
    }

    private void execute_fxxx_group(ushort op)
    {
        switch ((op & 0x01c0) >> 6)
        {
            case 0x0:
                {
                    execute_fxxx_000_group(op);
                    return;
                }

            case 0x1:
                {
                    execute_fxxx_001_group(op);
                    return;
                }

            case 0x2:
                {
                    execute_fxxx_010_group(op);
                    return;
                }

            case 0x3:
                {
                    execute_fxxx_011_group(op);
                    return;
                }

            case 0x4:
                {
                    execute_fxxx_100_group(op);
                    return;
                }

            case 0x5:
                {
                    execute_fxxx_101_group(op);
                    return;
                }

            case 0x6:
                {
                    execute_fxxx_110_group(op);
                    return;
                }

            case 0x7:
                {
                    execute_fxxx_111_group(op);
                    return;
                }
        }
    }
}
