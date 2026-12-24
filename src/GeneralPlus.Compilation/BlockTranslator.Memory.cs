// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using static GeneralPlus.Core.Cpu.Compilation.UnspArchitecture;
using static GeneralPlus.Core.Cpu.UnspCpu;

namespace GeneralPlus.Compilation;

/// <summary>Instructions with memory operands, and the checks that keep generated code to directly accessible memory.</summary>
public sealed partial class BlockTranslator
{
    /// <summary>r = r op [address] for a fixed address: the access is decided now.</summary>
    private void EmitDirectAlu(int index, ushort operation, int leftRegister, int target, uint address)
    {
        GetRegister(leftRegister, _left);
        if (operation != 0xd)
        {
            EmitConstantRead(index, address, _right);
        }
        EmitAlu(index, operation, target, address);
    }

    private void EmitBpOffsetAlu(int index, ushort op, ushort operation)
    {
        GetRegister(BpIndex);
        _code.I32Const(op & 0x3f).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And).LocalSet(_address);
        GetRegister((op >> 9) & 7, _left);
        if (operation == 0xd)
        {
            EmitDirectWrite(index, _left);
            return;
        }
        EmitDirectRead(index, _right);
        EmitAlu(index, operation, (op >> 9) & 7, 0);
    }

    // [A16] = left op right; the result, or for store the left register, is written.
    private void EmitStoreDirect16(int index, ushort op, ushort operation, uint address)
    {
        int rightRegister = (op >> 9) & 7;
        GetRegister(rightRegister, _right);
        GetRegister(op & 7, _left);
        if (operation == 0xd)
        {
            if (EmitConstantWriteCheck(index, address, out CompiledRegisterAccess storeKind))
            {
                EmitConstantWriteStore(address, _left, storeKind);
            }
            return;
        }
        if (operation is 0x4 or 0xc or 0x5 or 0x7 or 0xe or 0xf)
        {
            // Compare and test set flags only; undefined operations do nothing.
            if (operation is 0x4 or 0xc)
            {
                EmitAlu(index, operation, rightRegister == PcIndex ? PcIndex : 0, 0);
            }
            return;
        }
        // The write must be possible before the flags change.
        if (!EmitConstantWriteCheck(index, address, out CompiledRegisterAccess kind))
        {
            return;
        }
        bool flags = rightRegister != PcIndex;
        switch (operation)
        {
            case 0x0:
                Sum(false, false);
                break;
            case 0x1:
                Sum(true, false);
                break;
            case 0x2:
                Sum(false, true);
                break;
            case 0x3:
                Sum(true, true);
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
            default:
                Bitwise(StackOp.I32And);
                break;
        }
        if (flags)
        {
            if (operation <= 0x3)
            {
                UpdateNzsc(operation is 0x2 or 0x3);
            }
            else
            {
                UpdateNz();
            }
        }
        EmitConstantWriteStore(address, _result, kind);
    }

    /// <summary>
    /// A read of a fixed address: RAM, boot ROM and flash as any direct read;
    /// a plain register from its stored word; another stable register from the
    /// per-call cache; one that is zero while idle as zero then; anything else exits.
    /// </summary>
    private void EmitConstantRead(int index, uint address, int destination)
    {
        if (address < _layout.RamEnd || address - _layout.BootRomStart < _layout.BootRomEnd - _layout.BootRomStart
            || address - _layout.FlashStart < _layout.FlashEnd - _layout.FlashStart)
        {
            _code.I32Const((int)address).LocalSet(_address);
            EmitDirectRead(index, destination);
            return;
        }
        CompiledRegisterAccess access = _bus.CompiledAccess(address);
        if ((access & CompiledRegisterAccess.PlainRead) != 0)
        {
            GateFastPaths(index);
            _code.LocalGet(_ram).I32Const((int)(address * 2)).Op(StackOp.I32Add).I32Load16U().LocalSet(destination);
            return;
        }
        if ((access & CompiledRegisterAccess.ZeroWhileIdle) != 0)
        {
            GateFastPaths(index);
            Load(CompiledContext.IdleReadsZero);
            _code.Op(StackOp.I32Eqz).If();
            _depth++;
            ExitInterpret(index);
            _code.Op(StackOp.End);
            _depth--;
            _code.I32Const(0).LocalSet(destination);
            return;
        }
        bool stable = (access & CompiledRegisterAccess.StableRead) != 0;
        int slot = _cached.IndexOf(address);
        if (!stable || _storedRegisters.Contains(address) || (slot < 0 && _cached.Count == CompiledContext.CacheSlots))
        {
            ExitInterpret(index);
            return;
        }
        if (slot < 0)
        {
            slot = _cached.Count;
            _cached.Add(address);
        }
        GateFastPaths(index);
        Load(CompiledContext.Cache + (uint)(slot * 4));
        _code.LocalSet(destination);
    }

    /// <summary>
    /// The exits a write to a fixed address may need, emitted before the
    /// instruction changes anything. False when it always exits.
    /// </summary>
    private bool EmitConstantWriteCheck(int index, uint address, out CompiledRegisterAccess kind)
    {
        kind = CompiledRegisterAccess.PlainStore;
        if (address < _layout.RamEnd)
        {
            return true;
        }
        CompiledRegisterAccess access = _bus.CompiledAccess(address);
        kind = (access & CompiledRegisterAccess.PlainStore) != 0 ? CompiledRegisterAccess.PlainStore
            : (access & CompiledRegisterAccess.QueuedWrite) != 0 ? CompiledRegisterAccess.QueuedWrite
            : CompiledRegisterAccess.None;
        if (kind == CompiledRegisterAccess.None)
        {
            ExitInterpret(index);
            return false;
        }
        GateFastPaths(index);
        if (kind == CompiledRegisterAccess.QueuedWrite)
        {
            // A full queue: C# applies it and runs the instruction itself.
            _code.LocalGet(_queueCount).I32Const(CompiledContext.QueueCapacity).Op(StackOp.I32GeU).If();
            _depth++;
            ExitInterpret(index);
            _code.Op(StackOp.End);
            _depth--;
        }
        return true;
    }

    private void EmitConstantWriteStore(uint address, int source, CompiledRegisterAccess kind)
    {
        if (kind == CompiledRegisterAccess.QueuedWrite)
        {
            // Entry: address, old value, value, captured word; then the word is stored as usual.
            uint capture = _bus.QueuedWriteCapture(address);
            _code.LocalGet(_queue).LocalGet(_queueCount).I32Const(CompiledContext.QueueEntrySize).Op(StackOp.I32Mul).Op(StackOp.I32Add)
                .LocalTee(_queueEntry).I32Const((int)address).I32Store16();
            _code.LocalGet(_queueEntry).LocalGet(_ram).I32Const((int)(address * 2)).Op(StackOp.I32Add).I32Load16U().I32Store16(2);
            _code.LocalGet(_queueEntry).LocalGet(source).I32Store16(4);
            _code.LocalGet(_queueEntry).LocalGet(_ram).I32Const((int)(capture * 2)).Op(StackOp.I32Add).I32Load16U().I32Store16(6);
            _code.LocalGet(_queueCount).I32Const(1).Op(StackOp.I32Add).LocalSet(_queueCount);
        }
        StoreRam(address, () => _code.LocalGet(source));
    }

    // Exits when diagnostics observe the bus, so they see the access.
    private void GateFastPaths(int index)
    {
        Load(CompiledContext.FastPaths);
        _code.Op(StackOp.I32Eqz).If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    private void EmitIndirectAlu(int index, ushort op, ushort operation)
    {
        int target = (op >> 9) & 7;
        int mode = (op >> 3) & 7;
        int pointer = op & 7;
        bool segment = (mode & 4) != 0;
        int update = mode & 3;
        // The target is read before the pointer update, which may change it.
        GetRegister(target, _left);
        // _temporary = the pointer after a pre-increment, without committing it.
        GetRegister(pointer, _temporary);
        if (update == 3)
        {
            _code.LocalGet(_temporary).I32Const(1).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And).LocalSet(_temporary);
        }
        // _address = (segment ? DS (after a pre-increment carry) << 16 : 0) | pointer
        _code.LocalGet(_temporary);
        if (segment)
        {
            GetRegister(SrLocal);
            if (update == 3)
            {
                // A pre-increment that wraps carries into DS first.
                _code.LocalGet(_temporary).Op(StackOp.I32Eqz).I32Const(0x400).Op(StackOp.I32Mul).Op(StackOp.I32Add);
            }
            _code.I32Const(6).Op(StackOp.I32Shl).I32Const(0x3f0000).Op(StackOp.I32And).Op(StackOp.I32Or);
        }
        _code.LocalSet(_address);
        if (operation == 0xd)
        {
            EmitWriteCheck(index);
        }
        else
        {
            EmitReadCheck(index);
        }
        // The access is direct: commit the pointer update.
        switch (update)
        {
            case 1:
                GetRegister(pointer);
                _code.I32Const(1).Op(StackOp.I32Sub).I32Const(0xffff).Op(StackOp.I32And);
                SetRegister(pointer);
                if (segment)
                {
                    CarryIntoSegment(pointer, 0xffff, -0x400);
                }
                break;
            case 2:
                GetRegister(pointer);
                _code.I32Const(1).Op(StackOp.I32Add).I32Const(0xffff).Op(StackOp.I32And);
                SetRegister(pointer);
                if (segment)
                {
                    CarryIntoSegment(pointer, 0, 0x400);
                }
                break;
            case 3:
                _code.LocalGet(_temporary);
                SetRegister(pointer);
                if (segment)
                {
                    CarryIntoSegment(pointer, 0, 0x400);
                }
                break;
        }
        if (operation == 0xd)
        {
            WriteChecked(_left);
            return;
        }
        ReadChecked(_right);
        EmitAlu(index, operation, target, 0);
    }

    // SR += delta (32-bit, as the interpreter's uint arithmetic) when the pointer became value.
    // As UnspCpu.StepDataSegment: SR stays 16 bits, DS wraps within its six bits.
    private void CarryIntoSegment(int pointer, int value, int delta)
    {
        GetRegister(SrLocal);
        GetRegister(pointer);
        _code.I32Const(value).Op(StackOp.I32Eq).I32Const(delta).Op(StackOp.I32Mul).Op(StackOp.I32Add)
            .I32Const(0xffff).Op(StackOp.I32And);
        SetRegister(SrLocal);
    }

    /// <summary>Exits for C# to run the instruction when <c>_address</c> is not direct RAM, boot ROM or flash.</summary>
    private void EmitReadCheck(int index)
    {
        // if (!(address < RAM end || address in boot ROM || (flash && address in flash window))) exit
        _code.LocalGet(_address).I32Const((int)_layout.RamEnd).Op(StackOp.I32LtU);
        _code.LocalGet(_address).I32Const((int)_layout.BootRomStart).Op(StackOp.I32Sub).I32Const((int)(_layout.BootRomEnd - _layout.BootRomStart)).Op(StackOp.I32LtU)
            .Op(StackOp.I32Or);
        _code.LocalGet(_address).I32Const((int)_layout.FlashStart).Op(StackOp.I32Sub)
            .I32Const((int)(_layout.FlashEnd - _layout.FlashStart)).Op(StackOp.I32LtU)
            .LocalGet(_flash).I32Const(0).Op(StackOp.I32Ne).Op(StackOp.I32And).Op(StackOp.I32Or);
        _code.Op(StackOp.I32Eqz).If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    private void EmitWriteCheck(int index)
    {
        _code.LocalGet(_address).I32Const((int)_layout.RamEnd).Op(StackOp.I32GeU).If();
        _depth++;
        ExitInterpret(index);
        _code.Op(StackOp.End);
        _depth--;
    }

    /// <summary>Reads the checked _address into <paramref name="destination"/>: RAM and boot ROM as words, flash as two bytes.</summary>
    private void ReadChecked(int destination)
    {
        _code.LocalGet(_address).I32Const((int)_layout.FlashStart).Op(StackOp.I32GeU).If();
        _depth++;
        _code.LocalGet(_flash);
        _code.LocalGet(_address).I32Const((int)_layout.FlashStart).Op(StackOp.I32Sub).I32Const(1).Op(StackOp.I32Shl)
            .LocalGet(_flashMask).Op(StackOp.I32And).Op(StackOp.I32Add).I32Load16U().LocalSet(destination);
        _code.Op(StackOp.Else);
        _code.LocalGet(_ram).LocalGet(_address).I32Const(1).Op(StackOp.I32Shl).Op(StackOp.I32Add).I32Load16U().LocalSet(destination);
        _code.Op(StackOp.End);
        _depth--;
    }

    private void WriteChecked(int source)
    {
        _code.LocalGet(_ram).LocalGet(_address).I32Const(1).Op(StackOp.I32Shl).Op(StackOp.I32Add).LocalGet(source).I32Store16();
    }

    private void EmitDirectRead(int index, int destination)
    {
        EmitReadCheck(index);
        ReadChecked(destination);
    }

    private void EmitDirectWrite(int index, int source)
    {
        EmitWriteCheck(index);
        WriteChecked(source);
    }


    private void StoreRam(uint address, Action value)
    {
        _code.LocalGet(_ram).I32Const((int)(address * 2)).Op(StackOp.I32Add);
        value();
        _code.I32Store16();
    }
}
