// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>Finding the instructions that depend on the clock.</summary>
internal sealed partial class LoopReplay
{
    private Func<uint, ushort> _operands = static _ => 0;
    private int _nextClockRead;

    /// <summary>Follows the iteration from the slots varying at its start, emitting its operations.</summary>
    private bool Follow(ReadOnlySpan<LoopInstruction> instructions, ReadOnlySpan<LoopSnapshot> snapshots, ReadOnlySpan<LoopAccess> accesses)
    {
        _operations.Clear();
        _nextClockRead = 0;
        Array.Copy(_variesAtStart, _varies, SlotLimit);
        Array.Clear(_pushedStatus);
        for (int index = 0; index < instructions.Length; index++)
        {
            LoopInstruction instruction = instructions[index];
            ReadOnlySpan<LoopAccess> made = accesses.Slice(instruction.FirstAccess, instruction.AccessCount);
            if (!Step(instruction, made, in snapshots[index], in snapshots[index + 1]) || !FollowClockRead(instruction))
            {
                return false;
            }
        }
        return _nextClockRead == _clockReads.Count;
    }

    /// <summary>If the instruction requested a byte of the clock, the register that receives it varies from now on.</summary>
    private bool FollowClockRead(LoopInstruction instruction)
    {
        if (_nextClockRead == _clockReads.Count
            || _clockReads[_nextClockRead].Access >= instruction.FirstAccess + instruction.AccessCount)
        {
            return true;
        }
        int slot = SlotOf(_clockReads[_nextClockRead].Data);
        if (slot == None)
        {
            return false;
        }
        _varies[slot] = true;
        _pushedStatus[slot] = false;
        Emit(OperationKind.Clock, _nextClockRead, slot, None, 0, None, 0, 0);
        _nextClockRead++;
        return true;
    }

    private bool Step(LoopInstruction instruction, ReadOnlySpan<LoopAccess> accesses, in LoopSnapshot before, in LoopSnapshot after)
    {
        ushort op = instruction.Opcode;
        int group = op >> 12;
        int registerA = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        if (op is 0 or 0xffff || (group == 0xe && !(registerA == ProgramCounter && mode < 2)))
        {
            return Unmodelled(accesses);
        }
        if (group == 0xf)
        {
            return StepGroup15(op, accesses, in after);
        }
        if (registerA == ProgramCounter && mode < 2)
        {
            if (_varies[Flags] && UnspCpu.JumpConditionFlags(group) != 0)
            {
                bool taken = UnspCpu.JumpTaken(group, (int)(before.Registers[StatusRegister] & ArithmeticFlags) >> CarryBit);
                Emit(OperationKind.Jump, group, None, None, 0, None, taken ? (ushort)1 : (ushort)0, 0);
            }
            return accesses.IsEmpty;
        }
        int form = (mode << 4) | group;
        if (form == 0x2d)
        {
            return StepPush(op, accesses);
        }
        if (form == 0x29)
        {
            // RETI also restores interrupt state.
            return op == 0x9a98 ? Unmodelled(accesses) : StepPop(op, accesses);
        }
        if (group is 5 or 7 || mode == 2 || registerA == ProgramCounter)
        {
            return Unmodelled(accesses);
        }
        return StepAlu(instruction, accesses, in before, in after);
    }

    private bool StepGroup15(ushort op, ReadOnlySpan<LoopAccess> accesses, in LoopSnapshot after)
    {
        if ((op & 0xf3c0) == 0xf040)
        {
            return StepCall(accesses, in after);
        }
        if ((op & 0xf1e7) == 0xf161)
        {
            // CALL MR: the target comes from R3 and R4.
            return !_varies[3] && !_varies[4] && StepCall(accesses, in after);
        }
        if ((op & 0xffc0) == 0xfec0)
        {
            // GOTO MR
            return !_varies[3] && !_varies[4];
        }
        if ((op & 0xf1f8) == 0xf020)
        {
            // r = ds
            return StepSetRegister(op & 7);
        }
        if ((op & 0xf1f8) == 0xf028)
        {
            // ds = r
            return !ReadsVarying(op & 7);
        }
        // NOP, a far goto, ds = imm6, and the interrupt enables.
        return (op & 0xf1e7) == 0xf165 || (op & 0xffc0) is 0xfe80 or 0xfe00
            || (op & 0xf1ff) is (>= 0xf140 and <= 0xf143) or 0xf148 or 0xf149 or 0xf14c or 0xf14e
            || Unmodelled(accesses);
    }

    private bool StepSetRegister(int register)
    {
        if (register >= StatusRegister)
        {
            return false;
        }
        _varies[register] = false;
        return true;
    }

    /// <summary>A call pushes PC, then SR.</summary>
    private bool StepCall(ReadOnlySpan<LoopAccess> accesses, in LoopSnapshot after)
    {
        if (_varies[StackPointer] || accesses.Length != 2 || !accesses[0].Write || !accesses[1].Write
            || !StoreConstant(accesses[0].Address))
        {
            return false;
        }
        if (!_varies[Flags])
        {
            return StoreConstant(accesses[1].Address);
        }
        int slot = VaryingWord(accesses[1].Address);
        if (slot == None)
        {
            return false;
        }
        _pushedStatus[slot] = true;
        Emit(OperationKind.Merge, 0, slot, Flags, 0, None, after.Word, ArithmeticFlags);
        return true;
    }

    /// <summary>Push rA, rA-1, … to [rB].</summary>
    private bool StepPush(ushort op, ReadOnlySpan<LoopAccess> accesses)
    {
        int first = (op >> 9) & 7;
        int count = (op >> 3) & 7;
        int stack = op & 7;
        if (ReadsVarying(stack) || accesses.Length != count || first + 1 < count)
        {
            return false;
        }
        for (int index = 0; index < count; index++)
        {
            if (!accesses[index].Write || !Store(accesses[index].Address, first - index))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Pop rA+1, rA+2, … from [rB], one register at a time.</summary>
    private bool StepPop(ushort op, ReadOnlySpan<LoopAccess> accesses)
    {
        int first = ((op >> 9) & 7) + 1;
        int count = (op >> 3) & 7;
        int stack = op & 7;
        if (accesses.Length != count || first + count > ProgramCounter + 1)
        {
            return false;
        }
        for (int index = 0; index < count; index++)
        {
            if (ReadsVarying(stack) || accesses[index].Write)
            {
                return false;
            }
            int register = first + index;
            int slot = FindVarying(accesses[index].Address);
            if (register < StatusRegister)
            {
                _varies[register] = slot != None;
                if (slot != None)
                {
                    Emit(OperationKind.Merge, 0, register, slot, 0, None, 0, 0xffff);
                }
            }
            else if (slot == None)
            {
                if (register == StatusRegister)
                {
                    _varies[Flags] = false;
                }
            }
            else if (register == ProgramCounter || !_pushedStatus[slot])
            {
                return false;
            }
            else
            {
                _varies[Flags] = true;
                Emit(OperationKind.Merge, 0, Flags, slot, 0, None, 0, ArithmeticFlags);
            }
        }
        return true;
    }

    private bool StepAlu(LoopInstruction instruction, ReadOnlySpan<LoopAccess> accesses, in LoopSnapshot before, in LoopSnapshot after)
    {
        ushort op = instruction.Opcode;
        int operation = op >> 12;
        int registerA = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        int n = (op >> 3) & 7;
        int registerB = op & 7;
        int left = registerA;
        int right = None;
        ushort rightValue = 0;
        bool readsMemory = false;
        bool storesResult = operation == 13;
        switch (mode)
        {
            case 0:
                if (_varies[BasePointer])
                {
                    return false;
                }
                readsMemory = operation != 13;
                break;
            case 1:
                rightValue = (ushort)(op & 0x3f);
                break;
            case 3:
                if (ReadsVarying(registerB))
                {
                    return false;
                }
                readsMemory = operation != 13;
                break;
            case 4 when n == 1:
                left = registerB;
                rightValue = _operands(instruction.Address + 1);
                break;
            case 4 when n == 2:
                left = registerB;
                readsMemory = operation != 13;
                break;
            case 4 when n == 3:
                // [imm16] = rB op rA
                left = registerB;
                right = registerA;
                storesResult = operation is not (4 or 12);
                break;
            case 7:
                readsMemory = operation != 13;
                break;
            default:
                right = registerB;
                break;
        }
        bool shifts = mode is 5 or 6 || (mode == 4 && n >= 4);
        bool usesLeft = operation is not (6 or 9);
        if ((usesLeft && left >= StatusRegister) || right >= StatusRegister)
        {
            // SR or PC as a value.
            return Unmodelled(accesses);
        }
        ushort leftValue = (ushort)before.Registers[left];
        int leftSlot = usesLeft && _varies[left] ? left : None;
        int rightSlot = None;
        if (shifts)
        {
            rightSlot = StepShift(op, right, in before, out rightValue);
        }
        else if (right != None)
        {
            rightValue = (ushort)before.Registers[right];
            rightSlot = _varies[right] ? right : None;
        }
        bool rightKnown = true;
        if (readsMemory)
        {
            if (accesses.Length > 1 || (accesses.Length == 1 && accesses[0].Write))
            {
                return false;
            }
            rightSlot = accesses.Length == 1 ? FindVarying(accesses[0].Address) : None;
            // A register's word need not be what reading it returned.
            rightKnown = accesses.Length == 1 && IsRam(accesses[0].Address);
            rightValue = after.Word;
        }
        else if (!storesResult && !accesses.IsEmpty)
        {
            return false;
        }
        bool usesCarry = operation is 1 or 3;
        bool varies = leftSlot != None || rightSlot != None || (usesCarry && _varies[Flags]);
        ushort written = operation == 13 ? (ushort)0 : operation <= 4 ? ArithmeticFlags : LogicFlags;
        if (!varies)
        {
            SetConstantFlags(written, in after);
            return StoreResult(operation, registerA, storesResult, varies: false, accesses, out _);
        }
        if (rightSlot == None && !rightKnown)
        {
            return false;
        }
        if (!StoreResult(operation, registerA, storesResult, varies: true, accesses, out int destination))
        {
            return false;
        }
        if (written != 0 && !_varies[Flags])
        {
            // Flags the operation keeps, and its carry in, are still the same in every iteration.
            Emit(OperationKind.Set, 0, Flags, None, 0, None, (ushort)(before.Registers[StatusRegister] & ArithmeticFlags), 0);
            _varies[Flags] = true;
        }
        Emit(OperationKind.Arithmetic, operation, destination, leftSlot, leftValue, rightSlot, rightValue, written);
        return true;
    }

    /// <summary>Follows a shifted operand: its slot if it varies, else its value.</summary>
    private int StepShift(ushort op, int register, in LoopSnapshot before, out ushort value)
    {
        int form = (op >> 3) & 0x3f;
        value = (ushort)before.Registers[register];
        if (!_varies[register] && !_varies[ShiftBuffer])
        {
            var buffer = (ushort)before.ShiftBuffer;
            value = Shift(form, value, ref buffer);
            return None;
        }
        if (!_varies[ShiftBuffer])
        {
            Emit(OperationKind.Set, 0, ShiftBuffer, None, 0, None, (ushort)before.ShiftBuffer, 0);
            _varies[ShiftBuffer] = true;
        }
        Emit(OperationKind.Shift, form, Shifted, _varies[register] ? register : None, value, None, 0, 0);
        return Shifted;
    }

    /// <summary>Where an instruction's result goes, and whether that varies from now on.</summary>
    private bool StoreResult(int operation, int register, bool toMemory, bool varies, ReadOnlySpan<LoopAccess> accesses, out int destination)
    {
        destination = None;
        if (toMemory)
        {
            if (accesses.Length > 1 || (accesses.Length == 1 && !accesses[0].Write))
            {
                return false;
            }
            if (accesses.IsEmpty)
            {
                // A write the bus ignores.
                return true;
            }
            if (!varies)
            {
                return StoreConstant(accesses[0].Address);
            }
            destination = VaryingWord(accesses[0].Address);
            return destination != None;
        }
        if (operation is 4 or 12)
        {
            return true;
        }
        if (register >= StatusRegister)
        {
            // Loading SR replaces every flag; PC never gets here.
            _varies[Flags] &= varies;
            return !varies;
        }
        _varies[register] = varies;
        destination = varies ? register : None;
        return true;
    }

    private void SetConstantFlags(ushort written, in LoopSnapshot after)
    {
        if (written == 0 || !_varies[Flags])
        {
            return;
        }
        if (written == ArithmeticFlags)
        {
            _varies[Flags] = false;
            return;
        }
        Emit(OperationKind.Merge, 0, Flags, Flags, 0, None, (ushort)(after.Registers[StatusRegister] & written), (ushort)~written);
    }

    /// <summary>An instruction outside the model, allowed while nothing it could read varies.</summary>
    private bool Unmodelled(ReadOnlySpan<LoopAccess> accesses)
    {
        for (int slot = 0; slot <= ShiftBuffer; slot++)
        {
            if (_varies[slot])
            {
                return false;
            }
        }
        foreach (LoopAccess access in accesses)
        {
            if (access.Write ? !StoreConstant(access.Address) : FindVarying(access.Address) != None)
            {
                return false;
            }
        }
        return true;
    }

    private bool ReadsVarying(int register)
    {
        return register >= StatusRegister ? _varies[Flags] : _varies[register];
    }

    private int FindVarying(uint address)
    {
        return _wordSlots.TryGetValue(address, out int slot) && _varies[slot] ? slot : None;
    }

    private bool Store(uint address, int register)
    {
        if (!ReadsVarying(register))
        {
            return StoreConstant(address);
        }
        int slot = register < StatusRegister ? VaryingWord(address) : None;
        if (slot == None)
        {
            return false;
        }
        Emit(OperationKind.Merge, 0, slot, register, 0, None, 0, 0xffff);
        return true;
    }

    /// <summary>The slot of a word that a varying value is stored in, or <see cref="None"/> where it must not be.</summary>
    private int VaryingWord(uint address)
    {
        int slot = IsRam(address) ? SlotOf(address) : None;
        if (slot != None)
        {
            _varies[slot] = true;
            _pushedStatus[slot] = false;
        }
        return slot;
    }

    /// <summary>Records a store of the same value in every iteration.</summary>
    private bool StoreConstant(uint address)
    {
        if (_wordSlots.TryGetValue(address, out int slot))
        {
            _varies[slot] = false;
        }
        return true;
    }
}
