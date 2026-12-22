// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using static GeneralPlus.Core.Cpu.Compilation.UnspArchitecture;
using static GeneralPlus.Core.Cpu.UnspCpu;

namespace GeneralPlus.Compilation;

/// <summary>Calls, returns and jumps, and the block's loop back to its start.</summary>
public sealed partial class BlockTranslator
{
    private void StoreProgramCounterRegister(Action value)
    {
        _code.LocalGet(_context).AddressLoad(CompiledContext.State);
        value();
        _code.I32Store((uint)(PcIndex * 4));
    }

    // As SetRegisterProgramCounter: the PC register and SR's code-segment bits. The
    // 0xffc0 mask also clears SR bits above 15 that a data-segment carry set.
    private void SetProgramCounterRegisters(uint value)
    {
        StoreProgramCounterRegister(() => _code.I32Const((int)(value & 0xffff)));
        GetRegister(SrLocal);
        _code.I32Const(0xffc0).Op(StackOp.I32And).I32Const((int)((value >> 16) & 63)).Op(StackOp.I32Or);
        SetRegister(SrLocal);
    }

    // call A22: PC and SR, made current past the call, are pushed; then PC and the code segment load the target.
    private void EmitCall(int index, ushort op)
    {
        uint after = (_addresses[index] + 2) & ProgramCounterMask;
        uint target = _addresses[index + 1];
        EmitStackCheck(index, SpIndex, -1, 0);
        SetProgramCounterRegisters(after);
        StackAddress(SpIndex, 0);
        _code.I32Const((int)(after & 0xffff)).I32Store16();
        StepStack(SpIndex, -1);
        StackAddress(SpIndex, 0);
        GetRegister(SrLocal);
        _code.I32Store16();
        StepStack(SpIndex, -1);
        SetProgramCounterRegisters(((uint)(op & 0x3f) << 16) | (target & 0xffff));
    }

    // goto A22: a goto the block followed continues; one ending the block backwards reports a backward branch.
    private void EmitGoto(int index, ushort op)
    {
        uint origin = (_addresses[index] + 1) & ProgramCounterMask;
        uint target = _addresses[index + 1];
        SetProgramCounterRegisters(((uint)(op & 0x3f) << 16) | (target & 0xffff));
        AddCycles(index);
        if (target < origin)
        {
            SetExit(CompiledExit.CompletedBackward, index + 1, target);
        }
    }

    /// <summary>
    /// A return: the popped address is checked against the block's
    /// prediction before anything changes, and a mismatch exits for C#,
    /// which leaves the block as the executor does. A return the block did
    /// not predict ends it at the popped address.
    /// </summary>
    private void EmitReturn(int index, ushort op, uint predicted)
    {
        int count = (op >> 3) & 7;
        int register = (op >> 9) & 7;
        int stack = op & 7;
        uint origin = (_addresses[index] + 1) & ProgramCounterMask;
        EmitStackCheck(index, stack, 1, count);
        // _address = where it returns: the code segment of a popped SR, else the current one, and the popped PC.
        int srOffset = SrIndex - register;
        if (srOffset >= 1)
        {
            StackAddress(stack, srOffset);
            _code.I32Load16U().I32Const(63).Op(StackOp.I32And).I32Const(16).Op(StackOp.I32Shl);
        }
        else
        {
            _code.I32Const((int)(origin & 0x3f0000));
        }
        StackAddress(stack, count);
        _code.I32Load16U().Op(StackOp.I32Or).LocalSet(_address);
        if (predicted != NoTarget)
        {
            _code.LocalGet(_address).I32Const((int)predicted).Op(StackOp.I32Ne).If();
            _depth++;
            ExitInterpret(index);
            _code.Op(StackOp.End);
            _depth--;
        }
        SetProgramCounterRegisters(origin);
        for (int popped = 1; popped <= count; popped++)
        {
            StepStack(stack, 1);
            StackAddress(stack, 0);
            _code.I32Load16U();
            SetPoppedRegister(register + popped);
        }
        AddCycles(index);
        if (predicted == NoTarget)
        {
            SetExitAt(CompiledExit.Completed, index + 1, _address);
        }
    }


    private void EmitJump(int index, ushort op)
    {
        int condition = op >> 12;
        int mask = 0;
        for (int flags = 0; flags < 16; flags++)
        {
            mask |= JumpTaken(condition, flags) ? 1 << flags : 0;
        }
        uint after = (_addresses[index] + 1) & ProgramCounterMask;
        uint displacement = (uint)(op & 0x3f);
        bool backward = (op & 0x40) != 0;
        uint target = (after + (backward ? 0 - displacement : displacement)) & ProgramCounterMask;
        AddCycles(index);
        // if ((mask >> ((sr >> 6) & 15)) & 1) leave the block at the taken branch
        _code.I32Const(mask);
        GetRegister(SrLocal);
        _code.I32Const(CarryShift).Op(StackOp.I32ShrU).I32Const(15).Op(StackOp.I32And).Op(StackOp.I32ShrU)
            .I32Const(1).Op(StackOp.I32And);
        _code.If();
        _depth++;
        if (backward && target == _addresses[0])
        {
            EmitLoopBack(index);
        }
        SetExit(backward ? CompiledExit.BackwardBranch : CompiledExit.ForwardBranch, index, target);
        _code.Op(StackOp.End);
        _depth--;
    }

    /// <summary>
    /// The block's own taken jump back to its start: run the block again
    /// inside the call when the run loop would do nothing in between and
    /// would start the block again (C# sets the bounds per call).
    /// </summary>
    private void EmitLoopBack(int index)
    {
        // AllowLoop && pending + 3 < LoopLimit && looped + index + 1 < InstructionLimit
        Load(CompiledContext.AllowLoop);
        _code.LocalGet(_pending).I64Const(3).Op(StackOp.I64Add)
            .LocalGet(_context).I64Load(CompiledContext.LoopLimit).Op(StackOp.I64LtS).Op(StackOp.I32And);
        _code.LocalGet(_looped).I32Const(index + 1).Op(StackOp.I32Add);
        Load(CompiledContext.InstructionLimit);
        _code.Op(StackOp.I32LtS).Op(StackOp.I32And);
        _code.If();
        _depth++;
        // The taken branch costs three more cycles and empties the pipeline.
        _code.LocalGet(_pending).I64Const(3).Op(StackOp.I64Add).LocalSet(_pending);
        _code.LocalGet(_looped).I32Const(index + 1).Op(StackOp.I32Add).LocalSet(_looped);
        Load(CompiledContext.LoopStall0);
        _code.LocalSet(_stall0);
        Load(CompiledContext.LoopStall1);
        _code.LocalSet(_stall1);
        _code.I32Const(0).LocalSet(_entryPrevious);
        _code.I32Const(0).LocalSet(_start);
        _code.Br(_depth - 1);
        _code.Op(StackOp.End);
        _depth--;
    }
}
