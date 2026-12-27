// SPDX-License-Identifier: GPL-2.0-or-later
// copyright-holders:Segher Boessenkool, David Haywood
/*****************************************************************************

    SunPlus µ'nSP disassembler

    Copyright 2008-2017  Segher Boessenkool  <segher@kernel.crashing.org>
    Licensed under the terms of the GNU GPL, version 2
    http://www.gnu.org/licenses/old-licenses/gpl-2.0.txt

*****************************************************************************/
using System.Globalization;

namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>
/// Disassembles µ'nSP 2.0 instructions in the text style of the MAME
/// reference (<c>unsp_20_disassembler</c>), corrected where that text disagrees with execution.
/// </summary>
/// <remarks>
/// Instruction groups live in partial files: <c>.Alu</c> for the base ALU forms,
/// <c>.Exxx</c> for bit operations, multiplies and shifts, <c>.Fxxx</c> for
/// control and far-transfer instructions, and <c>.Extended</c> for the 2.0
/// extended-register group. <c>.Flow</c> tells the jumps, calls and returns among them.
/// </remarks>
public static partial class UnspDisassembler
{
    private const uint AddressMask = 0x3fffff;

    private static readonly string[] Registers = ["sp", "r1", "r2", "r3", "r4", "bp", "sr", "pc"];
    private static readonly string[] ExtendedRegisters = ["r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15"];

    // Relative jumps by condition, opcode bits 15..12.
    private static readonly string[] Jumps =
    [
        "jb", "jae", "jge", "jl", "jne", "je", "jpl", "jmi",
        "jbe", "ja", "jle", "jg", "jvc", "jvs", "jmp", "<inv>"
    ];

    /// <summary>Decodes the instruction at a word address, reading memory through <paramref name="peek"/>.</summary>
    public static DisassembledInstruction Decode(uint address, Func<uint, ushort> peek)
    {
        address &= AddressMask;
        ushort Read(uint word) => peek(word & AddressMask);
        var output = new Output();
        ushort opcode = Read(address);
        ushort next = Read(address + 1);
        int length = DecodeInstruction(output, (int)address, opcode, next, Read);
        var words = new ushort[length];
        for (int index = 0; index < length; index++)
        {
            words[index] = Read(address + (uint)index);
        }
        return new DisassembledInstruction(address, words, output.ToString(), FlowOf(opcode, next), output.Target, output.Memory, output.Number);
    }

    /// <returns>The instruction's length in words.</returns>
    private static int DecodeInstruction(Output output, int pc, int op, int ximm, Func<uint, ushort> read)
    {
        // All-zero and all-one words are invalid instructions.
        if (op is 0 or 0xffff)
        {
            output.Append("--");
            return 1;
        }
        int group = op >> 12;
        if (group == 0xf)
        {
            return DecodeFxxx(output, pc, op, ximm, read);
        }
        int registerA = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        if (registerA == 7 && mode < 2)
        {
            return DecodeJump(output, pc, op);
        }
        if (group == 0xe)
        {
            return DecodeExxx(output, op);
        }
        return DecodeAlu(output, op, ximm);
    }

    /// <summary>A conditional relative jump: PC + 1 plus or minus a 6-bit displacement.</summary>
    private static int DecodeJump(Output output, int pc, int op)
    {
        int displacement = op & 0x3f;
        int target = ((op & 0x40) == 0 ? pc + 1 + displacement : pc + 1 - displacement) & (int)AddressMask;
        output.Append($"{Jumps[op >> 12]} {Hex(target, 4)}");
        output.Target = (uint)target;
        return 1;
    }

    private static string Register(int index)
    {
        return Registers[index];
    }

    /// <summary>A four-bit register number: bit 3 selects R8–R15 over the base registers.</summary>
    private static string AnyRegister(int index)
    {
        return (index & 8) != 0 ? ExtendedRegisters[index & 7] : Registers[index & 7];
    }

    /// <summary>Lowercase hexadecimal of the value as unsigned, at least <paramref name="digits"/> long, as printf's %0Nx.</summary>
    private static string Hex(int value, int digits = 0)
    {
        return ((uint)value).ToString(digits == 0 ? "x" : "x" + digits.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }

    private static string Decimal(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
