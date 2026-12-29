// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>
/// Finds the instructions in memory that name an address. Nothing marks where
/// code is, so every word is tried as the start of an instruction and data can
/// look like a reference: <see cref="Unlikely"/> counts the matches that run
/// into invalid instructions. Addresses made from registers or DS are not found.
/// </summary>
public sealed class CrossReferences
{
    private const uint MemoryWords = 0x400000;
    private const ushort ExtendedPrefix = 0xff80;
    private const uint JumpReach = 64;
    // Instructions after a match that must be valid, unless the code ends first.
    private const int FollowedInstructions = 12;

    private readonly Func<uint, ushort> _peek;
    private readonly uint _target;
    private readonly List<CrossReference> _found = [];

    private CrossReferences(uint target, Func<uint, ushort> peek)
    {
        _target = target;
        _peek = address => peek(address & (MemoryWords - 1));
    }

    /// <summary>The possible references, by address.</summary>
    public IReadOnlyList<CrossReference> Found => _found;

    /// <summary>Matches left out because invalid instructions follow them, as in data.</summary>
    public int Unlikely { get; private set; }

    /// <summary>Searches the whole address space, as it is mapped now, for references to a word address.</summary>
    public static CrossReferences Find(uint target, Func<uint, ushort> peek)
    {
        ArgumentNullException.ThrowIfNull(peek);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(target, MemoryWords);
        var references = new CrossReferences(target, peek);
        references.Search();
        return references;
    }

    private void Search()
    {
        var low = (ushort)_target;
        ushort previous = 0;
        ushort word = _peek(0);
        ushort next = _peek(1);
        for (uint address = 0; address < MemoryWords; address++)
        {
            ushort afterNext = _peek(address + 2);
            bool named = next == low || NamesInSixBits(word)
                || (word == ExtendedPrefix && (afterNext == low || NamesInSixBits(next)));
            if ((named || IsNearJump(address, word)) && !IsRegister(address)
                && (previous != ExtendedPrefix || !IsPrefix(address - 1)))
            {
                Consider(address);
            }
            previous = word;
            word = next;
            next = afterNext;
        }
    }

    private bool IsNearJump(uint address, ushort word)
    {
        // Jumps wrap around the ends of memory.
        return (word & 0x0f80) == 0x0e00 && ((_target - address + JumpReach) & (MemoryWords - 1)) <= 2 * JumpReach;
    }

    private bool NamesInSixBits(ushort word)
    {
        return _target < 0x40 && (word & 0x1ff) == (0x1c0 | _target);
    }

    /// <summary>
    /// Whether an FF80 is taken for a prefix, so that the word after it is not an instruction of its own:
    /// the two make a valid instruction, and the FF80 cannot be the last word of one before it.
    /// </summary>
    private bool IsPrefix(uint address)
    {
        return !Decode(address).Text.Contains('<', StringComparison.Ordinal)
            && Decode(address - 1).Words.Length != 2
            && Decode(address - 2).Words.Length != 3;
    }

    private DisassembledInstruction Decode(uint address)
    {
        return UnspDisassembler.Decode(address & (MemoryWords - 1), _peek);
    }

    private void Consider(uint address)
    {
        DisassembledInstruction instruction = UnspDisassembler.Decode(address, _peek);
        if (KindOf(instruction) is not { } kind)
        {
            return;
        }
        if (IsFollowedByCode(instruction))
        {
            _found.Add(new CrossReference(instruction, kind));
        }
        else
        {
            Unlikely++;
        }
    }

    private CrossReferenceKind? KindOf(DisassembledInstruction instruction)
    {
        if (instruction.Target == _target)
        {
            return instruction.Flow == InstructionFlow.Call ? CrossReferenceKind.Call : CrossReferenceKind.Jump;
        }
        if (instruction.Memory is { } memory && memory.Address == _target)
        {
            return (memory.Reads, memory.Writes) switch
            {
                (true, true) => CrossReferenceKind.Modify,
                (false, true) => CrossReferenceKind.Write,
                _ => CrossReferenceKind.Read
            };
        }
        return instruction.Number == _target ? CrossReferenceKind.Number : null;
    }

    private bool IsFollowedByCode(DisassembledInstruction instruction)
    {
        for (int count = 0; count < FollowedInstructions && !EndsCode(instruction); count++)
        {
            instruction = UnspDisassembler.Decode(instruction.Address + (uint)instruction.Words.Length, _peek);
            if (instruction.Text.Contains('<', StringComparison.Ordinal) || instruction.Text == "--")
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>Whether what follows need not be code: a return, or a jump always taken.</summary>
    private static bool EndsCode(DisassembledInstruction instruction)
    {
        return instruction.Flow is InstructionFlow.NearJump or InstructionFlow.FarJump or InstructionFlow.Return
            || (instruction.Flow == InstructionFlow.CalculatedJump && !ChangesProgramCounterInPlace(instruction.Words[0]));
    }

    /// <summary>
    /// Whether an instruction with PC as its result is arithmetic on PC itself, such as "pc += r1". It is a
    /// valid jump, but data is full of them: taking one for the end of code lets more data pass for references.
    /// </summary>
    private static bool ChangesProgramCounterInPlace(ushort opcode)
    {
        const int Load = 9;
        const int FirstOtherGroup = 0xe;
        int operation = opcode >> 12;
        bool threeOperands = (opcode & 0x01c0) == 0x0100 && ((opcode >> 3) & 7) is 1 or 2;
        return operation < FirstOtherGroup && operation != Load && !threeOperands;
    }

    private static bool IsRegister(uint address)
    {
        return address is >= RegisterMap.First and <= RegisterMap.Last;
    }
}
