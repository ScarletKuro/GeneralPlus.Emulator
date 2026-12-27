// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/cpu/cpu.cpp (MAME u'nSP interpreter).
// Copyright Segher Boessenkool, Ryan Holtz, David Haywood.
// See LICENSE and THIRD_PARTY_NOTICES.md at the repository root.
using System.Runtime.CompilerServices;
namespace GeneralPlus.Core.Cpu;

// Base instruction decoding: pushes and pops, indirect operands, the generic decoder and the shared ALU operation.
public sealed partial class UnspCpu
{
    /// <summary>push rA-n, [rB]: stores n registers counting down from rA.</summary>
    private void ExecutePush(ushort op)
    {
        ushort count = (ushort)((op >> 3) & 7);
        ushort register = (ushort)((op >> 9) & 7);
        int stack = op & 7;
        while (count-- != 0)
        {
            // Counts past the first register are undefined; wrap within the register file.
            Push(RegisterAt(register-- & 7), ref RegisterAt(stack));
        }
    }

    /// <summary>
    /// Whether a reti now pops FR before SR and PC: only from an IRQ with
    /// nesting enabled, whose entry pushed FR. FIQ entry pushes only PC and SR,
    /// with or without nesting; FIQ handlers save FR themselves if they change it.
    /// </summary>
    private bool InterruptReturnPopsFr => State.NestedInterrupts != 0 && State.Fiq == 0;

    /// <summary>pop rA+1.., [rB], or reti (0x9a98).</summary>
    private void ExecutePopOrReturn(ushort op)
    {
        if (op == 0x9a98) // reti
        {
            if (InterruptReturnPopsFr)
            {
                SetFr(Pop(ref RegisterAt(SpIndex)));
            }

            RegisterAt(SrIndex) = Pop(ref RegisterAt(SpIndex));
            RegisterAt(PcIndex) = Pop(ref RegisterAt(SpIndex));

            // RETI leaves the innermost level: FIQ when active, otherwise IRQ.
            if (State.Fiq != 0)
            {
                State.Fiq = 0;
            }
            else
            {
                State.Irq = 0;
            }
            return;
        }

        ExecutePop(op);
    }

    /// <summary>pop rA+1 ... rA+count, [rB].</summary>
    private void ExecutePop(ushort op)
    {
        ushort count = (ushort)((op >> 3) & 7);
        ushort register = (ushort)((op >> 9) & 7);
        int stack = op & 7;
        while (count-- != 0)
        {
            RegisterAt(++register) = Pop(ref RegisterAt(stack));
        }
    }

    /// <summary>
    /// Operand of the r, [r] forms (op1 = 3): optional DS segment, and pre or
    /// post increment or decrement of the pointer register. Returns the value
    /// read (zero for stores) and the effective address.
    /// </summary>
    private ushort ReadIndirectOperand(ushort op, out uint r2)
    {
        ushort op0 = (ushort)((op >> 12) & 15);
        ushort opn = (ushort)((op >> 3) & 7);
        ushort opb = (ushort)(op & 7);
        ushort r1 = 0;
        r2 = 0;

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

                    RegisterAt(opb) = (ushort)(RegisterAt(opb) - 1);
                    if (RegisterAt(opb) == 0xffff)
                    {
                        StepDataSegment(-1);
                    }

                    break;
                case 2: // r, [<ds:>r++]
                    r2 = LongRegister(opb);
                    if (op0 != 0x0d)
                    {
                        r1 = Read16(r2);
                    }

                    RegisterAt(opb) = (ushort)(RegisterAt(opb) + 1);
                    if (RegisterAt(opb) == 0x0000)
                    {
                        StepDataSegment(1);
                    }

                    break;
                case 3: // r, [<ds:>++r]
                    RegisterAt(opb) = (ushort)(RegisterAt(opb) + 1);
                    if (RegisterAt(opb) == 0x0000)
                    {
                        StepDataSegment(1);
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
                    r2 = RegisterAt(opb);
                    if (op0 != 0x0d)
                    {
                        r1 = Read16(r2);
                    }

                    break;
                case 1: // r, [r--]
                    r2 = RegisterAt(opb);
                    if (op0 != 0x0d)
                    {
                        r1 = Read16(r2);
                    }

                    RegisterAt(opb) = (ushort)(RegisterAt(opb) - 1);
                    break;
                case 2: // r, [r++]
                    r2 = RegisterAt(opb);
                    if (op0 != 0x0d)
                    {
                        r1 = Read16(r2);
                    }

                    RegisterAt(opb) = (ushort)(RegisterAt(opb) + 1);
                    break;
                case 3: // r, [++r]
                    RegisterAt(opb) = (ushort)(RegisterAt(opb) + 1);
                    r2 = RegisterAt(opb);
                    if (op0 != 0x0d)
                    {
                        r1 = Read16(r2);
                    }

                    break;
            }
        }
        return r1;
    }

    private void ExecuteRemaining(ushort op)
    {
        uint lres = 0;
        ushort r0;
        ushort r1 = 0;
        uint r2 = 0;

        ushort op0 = (ushort)((op >> 12) & 15);
        ushort opa = (ushort)((op >> 9) & 7);
        ushort op1 = (ushort)((op >> 6) & 7);
        ushort opn = (ushort)((op >> 3) & 7);
        ushort opb = (ushort)(op & 7);

        byte lowerOp = (byte)((op1 << 4) | op0);

        if (lowerOp == 0x2d)
        {
            ExecutePush(op);
            return;
        }

        if (lowerOp == 0x29)
        {
            ExecutePopOrReturn(op);
            return;
        }

        // At this point, we should be dealing solely with ALU ops.

        r0 = (ushort)RegisterAt(opa);

        switch (op1)
        {
            case 0x00: // r, [bp+imm6]

                r2 = (ushort)(RegisterAt(BpIndex) + (op & 0x3f));
                if (op0 != 0x0d)
                {
                    r1 = Read16(r2);
                }

                break;

            case 0x01: // r, imm6

                r1 = (ushort)(op & 0x3f);
                break;

            case 0x03: // Indirect
                r1 = ReadIndirectOperand(op, out r2);
                break;

            case 0x04: // 16-bit ops
                switch (opn)
                {
                    case 0x00: // r

                        r1 = (ushort)RegisterAt(opb);
                        break;

                    case 0x01: // imm16

                        r0 = (ushort)RegisterAt(opb);
                        r1 = ReadInstructionWord();
                        AddLpc(1);
                        break;

                    case 0x02: // [imm16]

                        r0 = (ushort)RegisterAt(opb);
                        r2 = ReadInstructionWord();
                        AddLpc(1);

                        if (op0 != 0x0d)
                        {
                            r1 = Read16(r2);
                        }
                        break;

                    case 0x03: // store [imm16], r

                        r1 = r0;
                        r0 = (ushort)RegisterAt(opb);
                        r2 = ReadInstructionWord();
                        AddLpc(1);
                        // additional special case 'if (op1 == 0x04 && opn == 0x03)' write logic below
                        break;

                    default: // Shifted ops
                        {

                            uint shift = (RegisterAt(opb) << 4) | ShiftContext;
                            if ((shift & 0x80000) != 0)
                            {
                                shift |= 0xf00000;
                            }

                            shift >>= opn - 3;
                            ShiftContext = shift & 0x0f;
                            r1 = (ushort)(shift >> 4);
                            break;
                        }
                }
                break;

            case 0x05: // More shifted ops

                if ((opn & 4) != 0) // Shift right
                {
                    uint shift = ((RegisterAt(opb) << 4) | ShiftContext) >> (opn - 3);
                    ShiftContext = shift & 0x0f;
                    r1 = (ushort)(shift >> 4);
                }
                else // Shift left
                {
                    uint shift = ((ShiftContext << 16) | RegisterAt(opb)) << (opn + 1);
                    ShiftContext = (shift >> 16) & 0x0f;
                    r1 = (ushort)shift;
                }
                break;

            case 0x06: // Rotated ops
                {

                    uint shift = (((ShiftContext << 16) | RegisterAt(opb)) << 4) | ShiftContext;
                    if ((opn & 4) != 0) // Rotate right
                    {
                        shift >>= opn - 3;
                        ShiftContext = shift & 0x0f;
                    }
                    else
                    {
                        shift <<= opn + 1;
                        ShiftContext = (shift >> 20) & 0x0f;
                    }
                    r1 = (ushort)(shift >> 4);
                    break;
                }

            case 0x07: // Direct 6

                r2 = (uint)(op & 0x3f);
                if (op0 != 0x0d)
                {
                    r1 = Read16(r2);
                }
                break;
        }

        bool write = DoBasicAluOps(op0, ref lres, r0, r1, r2, opa != 7);

        if (write)
        {
            if (op1 == 0x04 && opn == 0x03) // store [imm16], r
            {
                Write16(r2, lres);
            }
            else
            {
                RegisterAt(opa) = (ushort)lres;
            }
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private bool DoBasicAluOps(ushort op0, ref uint lres, ushort r0, ushort r1, uint r2, bool updateFlags)
    {
        switch (op0)
        {
            case 0x00: // Add
                {
                    lres = (uint)(r0 + r1);
                    if (updateFlags)
                    {
                        UpdateNzsc(lres, r0, r1);
                    }

                    break;
                }
            case 0x01: // Add w/ carry
                {
                    uint c = ((RegisterAt(SrIndex) & Carry) != 0) ? 1u : 0u;
                    lres = (uint)(r0 + r1 + c);
                    if (updateFlags)
                    {
                        UpdateNzsc(lres, r0, r1);
                    }

                    break;
                }
            case 0x02: // Subtract
                lres = (uint)(r0 + (ushort)~r1 + 1u);
                if (updateFlags)
                {
                    UpdateNzsc(lres, r0, (ushort)~r1);
                }

                break;
            case 0x03: // Subtract w/ carry
                {
                    uint c = ((RegisterAt(SrIndex) & Carry) != 0) ? 1u : 0u;
                    lres = (uint)(r0 + (ushort)~r1 + c);
                    if (updateFlags)
                    {
                        UpdateNzsc(lres, r0, (ushort)~r1);
                    }

                    break;
                }
            case 0x04: // Compare
                lres = (uint)(r0 + (ushort)~r1 + 1u);
                if (updateFlags)
                {
                    UpdateNzsc(lres, r0, (ushort)~r1);
                }

                return false;
            case 0x06: // Negate
                lres = (uint)-r1;
                if (updateFlags)
                {
                    UpdateNz(lres);
                }

                break;
            case 0x08: // XOR
                lres = (uint)(r0 ^ r1);
                if (updateFlags)
                {
                    UpdateNz(lres);
                }

                break;
            case 0x09: // Load
                lres = r1;
                if (updateFlags)
                {
                    UpdateNz(lres);
                }

                break;
            case 0x0a: // OR
                lres = (uint)(r0 | r1);
                if (updateFlags)
                {
                    UpdateNz(lres);
                }

                break;
            case 0x0b: // AND
                lres = (uint)(r0 & r1);
                if (updateFlags)
                {
                    UpdateNz(lres);
                }

                break;
            case 0x0c: // Test
                lres = (uint)(r0 & r1);
                if (updateFlags)
                {
                    UpdateNz(lres);
                }

                return false;
            case 0x0d: // Store
                Write16(r2, r0);
                return false;

            default:
                // Undefined operations, such as 5 and 7, change nothing, as in the reference:
                // firmware for other u'nSP chips reaches them by jumping into the middle of
                // an instruction.
                return false;
        }

        return true;
    }
}
