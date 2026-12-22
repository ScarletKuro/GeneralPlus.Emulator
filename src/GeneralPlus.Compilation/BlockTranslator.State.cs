// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using static GeneralPlus.Core.Cpu.Compilation.UnspArchitecture;
using static GeneralPlus.Core.Cpu.UnspCpu;

namespace GeneralPlus.Compilation;

/// <summary>Guest registers, cycles and exits: what a block shares with the CPU.</summary>
public sealed partial class BlockTranslator
{
    private void EmitDataSegmentMove(ushort op)
    {
        if ((op & 0xffc0) == 0xfe00)
        {
            _code.I32Const(op & 0x3f).LocalSet(_temporary);
            SetDataSegment();
        }
        else if ((op & 0xf1f8) == 0xf020)
        {
            // rx = ds
            GetRegister(SrLocal);
            _code.I32Const(10).Op(StackOp.I32ShrU).I32Const(0x3f).Op(StackOp.I32And);
            SetRegister(op & 7);
        }
        else
        {
            // ds = rx
            GetRegister(op & 7, _temporary);
            SetDataSegment();
        }
    }

    private void SetDataSegment()
    {
        GetRegister(SrLocal);
        _code.I32Const(0x03ff).Op(StackOp.I32And);
        _code.LocalGet(_temporary).I32Const(0x3f).Op(StackOp.I32And).I32Const(10).Op(StackOp.I32Shl).Op(StackOp.I32Or);
        SetRegister(SrLocal);
    }

    private void AddCycles(int index)
    {
        int cycles = _instructions[index].Cycles;
        _code.LocalGet(_pending).I64Const(cycles);
        if (index < 2)
        {
            _code.LocalGet(index == 0 ? _stall0 : _stall1).Op(StackOp.I64ExtendI32S).Op(StackOp.I64Add);
        }
        _code.Op(StackOp.I64Add).LocalSet(_pending);
        _code.I32Const(cycles);
        if (index < 2)
        {
            _code.LocalGet(index == 0 ? _stall0 : _stall1).Op(StackOp.I32Add);
        }
        _code.LocalSet(_lastCycles);
    }

    private void ExitInterpret(int index)
    {
        SetExit(CompiledExit.Interpret, index, _addresses[index]);
    }

    // Records the exit and leaves through the exit block.
    private void SetExit(CompiledExit exit, int index, uint nextPc)
    {
        SetChainHazards(exit, index);
        _code.I32Const((int)exit).LocalSet(_exit);
        _code.I32Const(index).LocalSet(_exitIndex);
        _code.I32Const((int)nextPc).LocalSet(_nextPc);
        _code.Br(_depth);
    }

    // As SetExit, with the next program counter from a local.
    private void SetExitAt(CompiledExit exit, int index, int nextPc)
    {
        SetChainHazards(exit, index);
        _code.I32Const((int)exit).LocalSet(_exit);
        _code.I32Const(index).LocalSet(_exitIndex);
        _code.LocalGet(nextPc).LocalSet(_nextPc);
        _code.Br(_depth);
    }

    private void GetRegister(int register)
    {
        _code.LocalGet(_registerLocals[register]);
    }

    private void GetRegister(int register, int destination)
    {
        _code.LocalGet(_registerLocals[register]).LocalSet(destination);
    }

    // The low 16 bits of a register, as the interpreter's (ushort) reads take them.
    private void GetRegister16(int register, int destination)
    {
        _code.LocalGet(_registerLocals[register]).I32Const(0xffff).Op(StackOp.I32And).LocalSet(destination);
    }


    private void SetRegister(int register)
    {
        _code.LocalSet(_registerLocals[register]);
    }

    private void LoadState(int register)
    {
        _code.LocalGet(_context).AddressLoad(CompiledContext.State).I32Load((uint)(register * 4));
    }

    private void Load(uint offset)
    {
        _code.LocalGet(_context).I32Load(offset);
    }

    private void LoadAddress(uint offset)
    {
        _code.LocalGet(_context).AddressLoad(offset);
    }

    private void Store(uint offset, int local)
    {
        _code.LocalGet(_context).LocalGet(local).I32Store(offset);
    }
}
