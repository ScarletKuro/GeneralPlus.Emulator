// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using static GeneralPlus.Core.Cpu.Compilation.UnspArchitecture;
using static GeneralPlus.Core.Cpu.UnspCpu;

namespace GeneralPlus.Compilation;

/// <summary>Pushes and pops.</summary>
public sealed partial class BlockTranslator
{
    private static bool PopsStackPointer(ushort op)
    {
        int first = ((op >> 9) & 7) + 1;
        int stack = op & 7;
        return stack >= first && stack < first + ((op >> 3) & 7);
    }

    /// <summary>Exits unless the stack pointer plus each offset, as a 16-bit address, is direct RAM, before anything changes.</summary>
    private void EmitStackCheck(int index, int stack, int first, int last)
    {
        _code.I32Const(0);
        for (int offset = first; offset <= last; offset++)
        {
            GetRegister(stack);
            _code.I32Const(offset).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And)
                .I32Const((int)_layout.RamEnd).Op(StackOp.I32GeU).Op(StackOp.I32Or);
        }
        _code.If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    // push rA, rA-1, ...: each register is written at the stack pointer, which then decrements.
    private void EmitPush(int index, ushort op)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stack = op & 7;
        EmitStackCheck(index, stack, -(count - 1), 0);
        for (int pushed = 0; pushed < count; pushed++)
        {
            StackAddress(stack, 0);
            GetRegister(register - pushed);
            _code.I32Store16();
            StepStack(stack, -1);
        }
    }

    // pop rA+1, rA+2, ...: the stack pointer increments, then the word there is read.
    private void EmitPop(int index, ushort op)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stack = op & 7;
        EmitStackCheck(index, stack, 1, count);
        for (int popped = 1; popped <= count; popped++)
        {
            StepStack(stack, 1);
            StackAddress(stack, 0);
            _code.I32Load16U();
            SetPoppedRegister(register + popped);
        }
    }

    // Extended push or pop of R8-R15 (UnspCpu.ExecuteExtendedStack): bit 15 selects push,
    // bits 14-12 the count (0 means 8), bits 11-9 the last register pushed or the one
    // before the first popped, bits 3-0 the stack pointer.
    private static int ExtendedStackCount(ushort extension)
    {
        int count = (extension >> 12) & 7;
        return count == 0 ? 8 : count;
    }

    // The register an extended push (item 0, 1, ...) or pop (item 1, 2, ...) moves.
    private static int ExtendedStackRegister(ushort extension, int item)
    {
        int last = (extension >> 9) & 7;
        bool push = (extension & 0x8000) != 0;
        return ((push ? last - item : last + item) & 7) + 8;
    }

    private static int ExtendedStackRegisters(ushort extension)
    {
        int used = 1 << (extension & 15);
        int count = ExtendedStackCount(extension);
        bool push = (extension & 0x8000) != 0;
        for (int item = push ? 0 : 1; item < (push ? count : count + 1); item++)
        {
            used |= 1 << ExtendedStackRegister(extension, item);
        }
        return used;
    }

    private void EmitExtendedStack(int index, ushort extension)
    {
        int count = ExtendedStackCount(extension);
        int stack = extension & 15;
        if ((extension & 0x8000) != 0)
        {
            EmitStackCheck(index, stack, -(count - 1), 0);
            for (int item = 0; item < count; item++)
            {
                StackAddress(stack, 0);
                GetRegister(ExtendedStackRegister(extension, item));
                _code.I32Store16();
                StepStack(stack, -1);
            }
            return;
        }
        EmitStackCheck(index, stack, 1, count);
        for (int item = 1; item <= count; item++)
        {
            StepStack(stack, 1);
            StackAddress(stack, 0);
            _code.I32Load16U();
            SetRegister(ExtendedStackRegister(extension, item));
        }
    }

    // The RAM address of the word at the stack pointer plus offset, as a 16-bit address.
    private void StackAddress(int stack, int offset)
    {
        _code.LocalGet(_ram);
        GetRegister(stack);
        _code.I32Const(offset).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And)
            .I32Const(1).Op(StackOp.I32Shl).Op(StackOp.I32Add);
    }

    private void StepStack(int stack, int delta)
    {
        GetRegister(stack);
        _code.I32Const(delta).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And);
        SetRegister(stack);
    }

    // The value on the stack goes to a general register, SR, or the PC register in the state.
    private void SetPoppedRegister(int register)
    {
        if (register == PcIndex)
        {
            _code.LocalSet(_temporary);
            StoreProgramCounterRegister(() => _code.LocalGet(_temporary));
            return;
        }
        SetRegister(register);
    }
}
