// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using static GeneralPlus.Core.Cpu.Compilation.UnspArchitecture;
using static GeneralPlus.Core.Cpu.UnspCpu;

namespace GeneralPlus.Compilation;

/// <summary>Arithmetic, logic and shifts on registers, and the flags they set.</summary>
public sealed partial class BlockTranslator
{
    /// <summary>
    /// ALU on _left and _right into the target, with the interpreter's
    /// DoBasicAluOps semantics. Store (13) writes _left to
    /// <paramref name="constantAddress"/>, as the register forms do.
    /// </summary>
    private void EmitAlu(int index, ushort operation, int target, uint constantAddress)
    {
        bool flags = target != PcIndex;
        switch (operation)
        {
            case 0x0:
                Sum(carry: false, subtract: false);
                break;
            case 0x1:
                Sum(carry: true, subtract: false);
                break;
            case 0x2:
            case 0x4:
                Sum(carry: false, subtract: true);
                break;
            case 0x3:
                Sum(carry: true, subtract: true);
                break;
            case 0x6:
                _code.I32Const(0).LocalGet(_right).Op(StackOp.I32Sub).LocalSet(_result);
                break;
            case 0x8:
                Bitwise(StackOp.I32Xor);
                break;
            case 0x9:
                _code.LocalGet(_right).LocalSet(_result);
                break;
            case 0xa:
                Bitwise(StackOp.I32Or);
                break;
            case 0xb:
            case 0xc:
                Bitwise(StackOp.I32And);
                break;
            case 0xd:
                // Store: no flags, no register.
                if (EmitConstantWriteCheck(index, constantAddress, out CompiledRegisterAccess kind))
                {
                    EmitConstantWriteStore(constantAddress, _left, kind);
                }
                return;
            default:
                // Undefined operations change nothing.
                return;
        }
        if (flags)
        {
            if (operation is 0x0 or 0x1 or 0x2 or 0x3 or 0x4)
            {
                UpdateNzsc(subtract: operation is 0x2 or 0x3 or 0x4);
            }
            else
            {
                UpdateNz();
            }
        }
        if (operation is not (0x4 or 0xc))
        {
            _code.LocalGet(_result).I32Const(0xffff).Op(StackOp.I32And);
            SetRegister(target);
        }
    }

    /// <summary>
    /// rA op= rB asr/lsl/lsr/rol/ror n, as ExecuteRemaining: the operand is rB
    /// shifted through the 4-bit shift buffer, which keeps the bits shifted out
    /// (the buffer of the current interrupt level, at
    /// <see cref="CompiledContext.ShiftBuffer"/>). The buffer changes even when
    /// the operation itself does nothing.
    /// </summary>
    private void EmitShifted(int index, ushort op, ushort operation)
    {
        int mode = (op >> 6) & 7;
        int amount = (op >> 3) & 7;
        bool right = (amount & 4) != 0;
        int distance = right ? amount - 3 : amount + 1;
        int target = (op >> 9) & 7;
        GetRegister(target, _left);
        LoadAddress(CompiledContext.ShiftBuffer);
        _code.LocalSet(_shiftBuffer);
        // _right = the buffer.
        _code.LocalGet(_shiftBuffer).I32Load().LocalSet(_right);
        switch (mode)
        {
            case 4:
                // asr: (rB << 4 | buffer) as a sign-extended 20-bit value, shifted right.
                GetRegister(op & 7);
                _code.I32Const(4).Op(StackOp.I32Shl).LocalGet(_right).Op(StackOp.I32Or)
                    .I32Const(12).Op(StackOp.I32Shl).I32Const(12).Op(StackOp.I32ShrS)
                    .I32Const(distance).Op(StackOp.I32ShrS).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, 0);
                SetShiftedOperand(4);
                break;
            case 5 when right:
                // lsr: (rB << 4 | buffer) shifted right.
                GetRegister(op & 7);
                _code.I32Const(4).Op(StackOp.I32Shl).LocalGet(_right).Op(StackOp.I32Or)
                    .I32Const(distance).Op(StackOp.I32ShrU).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, 0);
                SetShiftedOperand(4);
                break;
            case 5:
                // lsl: (buffer << 16 | rB) shifted left.
                _code.LocalGet(_right).I32Const(16).Op(StackOp.I32Shl);
                GetRegister(op & 7);
                _code.Op(StackOp.I32Or).I32Const(distance).Op(StackOp.I32Shl).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, 16);
                SetShiftedOperand(0);
                break;
            default:
                // rol/ror: ((buffer << 16 | rB) << 4 | buffer) shifted.
                _code.LocalGet(_right).I32Const(16).Op(StackOp.I32Shl);
                GetRegister(op & 7);
                _code.Op(StackOp.I32Or).I32Const(4).Op(StackOp.I32Shl).LocalGet(_right).Op(StackOp.I32Or)
                    .I32Const(distance).Op(right ? StackOp.I32ShrU : StackOp.I32Shl).LocalSet(_temporary);
                StoreShiftBuffer(_temporary, right ? 0 : 20);
                SetShiftedOperand(4);
                break;
        }
        EmitAlu(index, operation, target, constantAddress: 0);
    }

    // buffer = (shifted >> position) & 15
    private void StoreShiftBuffer(int shifted, int position)
    {
        _code.LocalGet(_shiftBuffer).LocalGet(shifted).I32Const(position).Op(StackOp.I32ShrU)
            .I32Const(15).Op(StackOp.I32And).I32Store();
    }

    // _right = (_temporary >> position) & 0xffff: the operand.
    private void SetShiftedOperand(int position)
    {
        _code.LocalGet(_temporary).I32Const(position).Op(StackOp.I32ShrU)
            .I32Const(0xffff).Op(StackOp.I32And).LocalSet(_right);
    }

    // _result = _left + (subtract ? ~_right : _right) + (carry ? C : subtract ? 1 : 0)
    private void Sum(bool carry, bool subtract)
    {
        _code.LocalGet(_left).LocalGet(_right);
        if (subtract)
        {
            _code.I32Const(0xffff).Op(StackOp.I32Xor);
        }
        _code.Op(StackOp.I32Add);
        if (carry)
        {
            GetRegister(SrLocal);
            _code.I32Const(CarryShift).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And).Op(StackOp.I32Add);
        }
        else if (subtract)
        {
            _code.I32Const(1).Op(StackOp.I32Add);
        }
        _code.LocalSet(_result);
    }

    private void Bitwise(StackOp op)
    {
        _code.LocalGet(_left).LocalGet(_right).Op(op).LocalSet(_result);
    }

    private void UpdateNzsc(bool subtract)
    {
        // carry = bit 16; sign = carry ^ bit 15 of (left ^ right'), right' = ~right for subtraction.
        GetRegister(SrLocal);
        _code.I32Const(unchecked((int)~(Negative | Zero | Sign | Carry))).Op(StackOp.I32And);
        NegativeAndZero();
        _code.LocalGet(_result).I32Const(16).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And).LocalTee(_temporary)
            .I32Const(CarryShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        _code.LocalGet(_temporary).LocalGet(_left).LocalGet(_right);
        if (subtract)
        {
            _code.I32Const(0xffff).Op(StackOp.I32Xor);
        }
        _code.Op(StackOp.I32Xor).I32Const(15).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And).Op(StackOp.I32Xor)
            .I32Const(SignShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        SetRegister(SrLocal);
    }

    private void UpdateNz()
    {
        GetRegister(SrLocal);
        _code.I32Const(unchecked((int)~(Negative | Zero))).Op(StackOp.I32And);
        NegativeAndZero();
        SetRegister(SrLocal);
    }

    // Ors N (bit 15 of the result) and Z (low 16 bits zero) into the value on the stack.
    private void NegativeAndZero()
    {
        _code.LocalGet(_result).I32Const(15).Op(StackOp.I32ShrU).I32Const(1).Op(StackOp.I32And)
            .I32Const(NegativeShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        _code.LocalGet(_result).I32Const(0xffff).Op(StackOp.I32And).Op(StackOp.I32Eqz)
            .I32Const(ZeroShift).Op(StackOp.I32Shl).Op(StackOp.I32Or);
    }
}
