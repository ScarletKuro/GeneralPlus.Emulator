// SPDX-License-Identifier: GPL-2.0-or-later
// copyright-holders:Segher Boessenkool, David Haywood
/*****************************************************************************

    SunPlus µ'nSP disassembler

    Copyright 2008-2017  Segher Boessenkool  <segher@kernel.crashing.org>
    Licensed under the terms of the GNU GPL, version 2
    http://www.gnu.org/licenses/old-licenses/gpl-2.0.txt

*****************************************************************************/
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GeneralPlus.Diagnostics;

public static class UnspDisassembler
{
    private static readonly int m_iso = 20;

    public static DisassembledInstruction Decode(uint address, Func<uint, ushort> peek)
    {
        address &= 0x3fffff;
        ushort Read(uint word) => peek(word & 0x3fffff);
        var text = new StringBuilder();
        int length = disassemble(text, (int)address, Read, Read);
        ushort[] words = Enumerable.Range(0, Math.Clamp(length, 1, 3)).Select(index => Read(address + (uint)index))
            .ToArray();
        return new DisassembledInstruction(address, words, text.ToString());
    }

    private static void Print(StringBuilder text, string format, params object[] arguments)
    {
        int index = 0;
        text.Append(Regex.Replace(format, "%([0-9]*)([sdxX])", match =>
        {
            object value = arguments[index++];
            string kind = match.Groups[2].Value;
            if (kind == "s")
            {
                return (string)value;
            }

            long number = Convert.ToInt64(value, CultureInfo.InvariantCulture);
            return kind == "d"
                ? number.ToString("D", CultureInfo.InvariantCulture)
                : unchecked((uint)number).ToString(kind + match.Groups[1].Value, CultureInfo.InvariantCulture);
        }));
    }

    private static readonly string[] regs =
    [
        "sp", "r1", "r2", "r3", "r4", "bp", "sr", "pc"
    ];

    private static readonly string[] bitops =
    [
        "tstb", "setb", "clrb", "invb"
    ];

    private static readonly string[] signmodes =
    [
        "uu", "us", "su?", "ss" // su? might be invalid
    ];

    private static readonly string[] lsft =
    [
        "asr", "asror", "lsl", "lslor", "lsr", "lsror", "rol", "ror"
    ];

    private static readonly string[] extregs =
    [
        "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15"
    ];


    // TODO: use alu_op_start-like formatting
    private static readonly string[] aluops =
    [
        "add", "adc", "sub", "sbc", "cmp", "(invalid)", "neg", "--", "xor", "load", "or", "and", "test", "store",
        "(invalid)", "(invalid)"
    ];

    private static readonly string[] forms =
    [
        "[%s]", "[%s--]", "[%s++]", "[++%s]"
    ];

    private static int opcode_alignment()
    {
        return 1;
    }

    private static void print_alu_op_start(StringBuilder stream, int op0, int opA)
    {
        string[] alu_op_start =
        {
            "%s += ",
            "%s += ", // with carry
            "%s -= ",
            "%s -= ", // with carry
            "cmp %s, ",
            "<BAD>",
            "%s =- ", // neg
            "<BAD>",
            "%s ^= ",
            "%s = ", // load
            "%s |= ",
            "%s &= ",
            "test %s, ",
            "store", // syntax changes
            "<BAD>", // bad
            "<BAD>", // bad
        };

        Print(stream, alu_op_start[op0], regs[opA]);
    }

    private static void print_alu_op3(StringBuilder stream, int op0, int opB)
    {
        string[] alu_op3 =
        {
            "%s + ",
            "%s + ", // with carry
            "%s - ",
            "%s - ", // with carry
            "cmp %s, ",
            "<BAD>",
            "-", // neg
            "<BAD>",
            "%s ^ ",
            "", // load
            "%s | ",
            "%s & ",
            "test %s, ",
            "store", // syntax changes
            "<BAD>",
            "<BAD>",
        };

        Print(stream, alu_op3[op0], regs[opB]);
    }

    private static void print_mul(StringBuilder stream, int op)
    {
        int rs = (op & 0x0007) >> 0;
        //         (op & 0x0078) >> 3; fixed 0001
        //         (op & 0x0080) >> 7; fixed 0
        int srd = (op & 0x0100) >> 8;
        int rd = (op & 0x0e00) >> 9;
        int srs = (op & 0x1000) >> 12;
        //         (op & 0xe000) >> 13; fixed 111

        int sign = (srd << 1) | srs;

        Print(stream, "MR = %s*%s, %s", regs[rd], regs[rs], signmodes[sign]);
    }

    private static void print_muls(StringBuilder stream, int op)
    {
        int rs = (op & 0x0007) >> 0;
        int size = (op & 0x0078) >> 3;
        //         (op & 0x0080) >> 7; fixed 1
        int srd = (op & 0x0100) >> 8;
        int rd = (op & 0x0e00) >> 9;
        int srs = (op & 0x1000) >> 12;
        //         (op & 0xe000) >> 13; fixed 111

        int sign = (srd << 1) | srs;
        if (size == 0)
        {
            size = 16;
        }

        Print(stream, "MR = [%s]*[%s], %s, %d", regs[rd], regs[rs], signmodes[sign], size);
    }


    private static void print_alu_op_end(StringBuilder stream, int op0)
    {
        if (op0 == 1 || op0 == 3)
        {
            Print(stream, ", carry");
        }
    }

    private static void print_indirect_op(StringBuilder stream, int opN, int opB)
    {
        if ((opN & 4) != 0)
        {
            Print(stream, "ds:");
        }

        Print(stream, forms[opN & 3], regs[opB]);
    }

    private static int disassemble_code(StringBuilder stream, int pc, int op, int ximm, Func<uint, ushort> opcodes)
    {
        int len = 1;

        // all-zero and all-one are invalid insns:
        if (op == 0 || op == 0xffff)
        {
            Print(stream, "--");
            return len;
        }

        int op0 = (op >> 12);

        if (op0 == 0xf)
        {
            return disassemble_fxxx_group(stream, pc, op, ximm, opcodes);
        }

        int opA = (op >> 9) & 7;
        int op1 = (op >> 6) & 7;

        if (op0 < 15 && opA == 7 && op1 < 2)
        {
            return disassemble_jumps(stream, pc, op);
        }

        if (op0 == 0xe)
        {
            return disassemble_exxx_group(stream, pc, op, ximm);
        }

        return disassemble_remaining(stream, pc, op, ximm, opcodes);
    }

    private static int disassemble(StringBuilder stream, int pc, Func<uint, ushort> opcodes,
        Func<uint, ushort> parameters)
    {
        int op = opcodes((uint)(pc));
        int imm16 = opcodes((uint)(pc + 1));

        return disassemble_code(stream, pc, op, imm16, opcodes);
    }
    private static int BaseExtended(StringBuilder stream, int pc, int op, int ximm, Func<uint, ushort> opcodes)
    {
        // shouldn't get here anyway
        int len = 1;
        Print(stream, "<UNKNOWN EXTENDED>");
        return len;
    }

    private static int disassemble_extended_group(StringBuilder stream, int pc, int op, int ximm,
        Func<uint, ushort> opcodes)
    {
        int len = 2;

        switch ((ximm & 0x01f0) >> 4)
        {
            case 0x00:
            case 0x10:
            {
                // 2 param form

                // Ext Register Ra = Ra op Rb
                int aluop = (ximm & 0xf000) >> 12;
                int rb = (ximm & 0x000f) >> 0;
                int ra = (ximm & 0x0e00) >> 9;
                ra |= (ximm & 0x0100) >> 5;

                switch (aluop)
                {
                    case 0x00: // add
                        // A += B
                        Print(stream, "(Extended group 0) %s += %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x01: // adc
                        // A += B, Carry
                        Print(stream, "(Extended group 0) %s += %s, carry",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x02: // sub
                        // A -= B
                        Print(stream, "(Extended group 0) %s -= %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x03: // sbc
                        // A -= B, Carry
                        Print(stream, "(Extended group 0) %s -= %s, carry",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x04: // cmp
                        // CMP A,B
                        Print(stream, "(Extended group 0) cmp %s, %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x06: // neg
                        // A = -B
                        Print(stream, "(Extended group 0) %s = -%s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x08: // xor
                        // A ^= B
                        Print(stream, "(Extended group 0) %s ^= %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x09: // load
                        // A = B
                        Print(stream, "(Extended group 0) %s = %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x0a: // or
                        // A |= B
                        Print(stream, "(Extended group 0) %s |= %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x0b: // and
                        // A &= B
                        Print(stream, "(Extended group 0) %s &= %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x0c: // test
                        // TEST A,B
                        Print(stream, "(Extended group 0) test %s, %s",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x0d: // store
                        // B = A
                        Print(stream, "(Extended group 0) %s = %s",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 0) <INVALID Ra = Ra op Rb form>");
                        break;
                }

                return len;
            }
            case 0x02:
            {
                // register decoding could be incorrect here

                // Ext Push/Pop
                if ((ximm & 0x8000) != 0)
                {
                    int rb = (ximm & 0x000f) >> 0;
                    int size = (ximm & 0x7000) >> 12;
                    int rx = (ximm & 0x0e00) >> 9;

                    if (size == 0)
                    {
                        size = 8;
                    }

                    int start = rx;
                    int end = (start - (size - 1)) & 7;

                    Print(stream, "(Extended group) push %s, %s to [%s]",
                        extregs[start],
                        extregs[end],
                        ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                }
                else
                {
                    int rb = (ximm & 0x000f) >> 0;
                    int size = (ximm & 0x7000) >> 12;
                    int rx = (ximm & 0x0e00) >> 9;

                    if (size == 0)
                    {
                        size = 8;
                    }

                    int start = (rx + 1) & 7;
                    int end = (start + (size - 1)) & 7;

                    Print(stream, "(Extended group) pop %s, %s from [%s]",
                        extregs[start],
                        extregs[end],
                        ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                }

                return len;
            }
            case 0x04:
            case 0x14:
            {
                // 3 param form

                // Ra=Rb op IMM16

                // A = Ra
                // B = Rb
                // C = IMM16

                len = 3;
                int imm16_2 = opcodes((uint)(pc + 2));
                int aluop = (ximm & 0xf000) >> 12;
                int rb = (ximm & 0x000f) >> 0;
                int ra = (ximm & 0x0e00) >> 9;
                ra |= (ximm & 0x0100) >> 5;

                switch (aluop)
                {
                    case 0x00: // add
                        // A = B + C
                        Print(stream, "(Extended group 1) %s = %s + %04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x01: // adc
                        // A = B + C, Carry
                        Print(stream, "(Extended group 1) %s = %s + %04x, carry",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x02: // sub
                        // A = B - C
                        Print(stream, "(Extended group 1) %s = %s - %04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x03: // sbc
                        // A = B - C, Carry
                        Print(stream, "(Extended group 1) %s = %s - %04x, carry",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x04: // cmp
                        // CMP B,C
                        Print(stream, "(Extended group 1) cmp %s, %04x",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x06: // neg
                        // A = -C
                        Print(stream, "(Extended group 1) %s = -%04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , imm16_2);
                        break;

                    case 0x08: // xor
                        // A = B ^ C
                        Print(stream, "(Extended group 1) %s = %s ^ %04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x09: // load
                        // A = C
                        Print(stream, "(Extended group 1) %s = %04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , imm16_2);
                        break;

                    case 0x0a: // or
                        // A = B | C
                        Print(stream, "(Extended group 1) %s = %s | %04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x0b: // and
                        // A = B & C
                        Print(stream, "(Extended group 1) %s = %s & %04x",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x0c: // test
                        // TEST B,C
                        Print(stream, "(Extended group 1) test %s, %04x",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x0d: // store, C = B, invalid for this mode (would store to immediate)
                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 1) <INVALID Ra=Rb op IMM16 form>");
                        break;
                }

                return len;
            }

            case 0x06:
            case 0x16:
            {
                // 3 param form

                // Ra = Rb op [A16]

                // A = Ra
                // B = Rb
                // C = [A16]

                len = 3;
                int imm16_2 = opcodes((uint)(pc + 2));
                int aluop = (ximm & 0xf000) >> 12;
                int rb = (ximm & 0x000f) >> 0;
                int ra = (ximm & 0x0e00) >> 9;
                ra |= (ximm & 0x0100) >> 5;


                switch (aluop)
                {
                    case 0x00: // add
                        // A = B + C
                        Print(stream, "(Extended group 2) %s = %s + [%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x01: // adc
                        // A = B + C, Carry
                        Print(stream, "(Extended group 2) %s = %s + [%04x], carry",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x02: // sub
                        // A = B - C
                        Print(stream, "(Extended group 2) %s = %s - [%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x03: // sbc
                        // A = B - C, Carry
                        Print(stream, "(Extended group 2) %s = %s - [%04x], carry",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x04: // cmp
                        // CMP B,C
                        Print(stream, "(Extended group 2) cmp %s, [%04x]",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x06: // neg
                        // A = -C
                        Print(stream, "(Extended group 2) %s = -[%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , imm16_2);
                        break;

                    case 0x08: // xor
                        // A = B ^ C
                        Print(stream, "(Extended group 2) %s = %s ^ [%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x09: // load
                        // A = C
                        Print(stream, "(Extended group 2) %s = [%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , imm16_2);
                        break;

                    case 0x0a: // or
                        // A = B | C
                        Print(stream, "(Extended group 2) %s = %s | [%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x0b: // and
                        // A = B & C
                        Print(stream, "(Extended group 2) %s = %s & [%04x]",
                            ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x0c: // test
                        // TEST B,C
                        Print(stream, "(Extended group 2) test %s, [%04x]",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , imm16_2);
                        break;

                    case 0x0d: // store
                        // C = B
                        Print(stream, "(Extended group 2) [%04x] = %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 2) <INVALID Ra = Rb op [A16] form>");
                        break;
                }


                return len;
            }

            case 0x07:
            case 0x17:
            {
                // 3 param form

                //[A16] = Ra op Rb

                // A = [A16]
                // B = Rb
                // C = Ra

                len = 3;
                int imm16_2 = opcodes((uint)(pc + 2));
                int aluop = (ximm & 0xf000) >> 12;
                int rb = (ximm & 0x000f) >> 0;
                int ra = (ximm & 0x0e00) >> 9;
                ra |= (ximm & 0x0100) >> 5;

                switch (aluop)
                {
                    case 0x00: // add
                        // A = B + C
                        Print(stream, "(Extended group 3) [%04x] = %s + %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x01: // adc
                        // A = B + C, Carry
                        Print(stream, "(Extended group 3) [%04x] = %s + %s, carry", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x02: // sub
                        // A = B - C
                        Print(stream, "(Extended group 3) [%04x] = %s - %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x03: // sbc
                        // A = B - C, Carry
                        Print(stream, "(Extended group 3) [%04x] = %s - %s, carry", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x04: // cmp  (is this even a valid form? [A16] not even used)
                        // CMP B,C
                        Print(stream, "(Extended group 3) cmp %s, %s",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x06: // neg
                        // A = -C
                        Print(stream, "(Extended group 3) [%04x] = -%s", imm16_2
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x08: // xor
                        // A = B ^ C
                        Print(stream, "(Extended group 3) [%04x] = %s ^ %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x09: // load
                        // A = C
                        Print(stream, "(Extended group 3) [%04x] = %s", imm16_2
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x0a: // or
                        // A = B | C
                        Print(stream, "(Extended group 3) [%04x] = %s | %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x0b: // and
                        // A = B & C
                        Print(stream, "(Extended group 3) [%04x] = %s & %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x0c: // test  (is this even a valid form? [A16] not even used)
                        // TEST B,C
                        Print(stream, "(Extended group 3) test %s, %s",
                            ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]
                            , ((ra & 0x8) != 0) ? extregs[ra & 0x7] : regs[ra & 0x7]);
                        break;

                    case 0x0d: // store  (is this even a valid form? [A16] not even used)
                        // C = B
                        Print(stream, "(Extended group 3) [%04x] = %s", imm16_2
                            , ((rb & 0x8) != 0) ? extregs[rb & 0x7] : regs[rb & 0x7]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 3) <INVALID [A16] = Ra op Rb form>");
                        break;
                }

                return len;
            }

            case 0x08:
            case 0x09:
            {
                // Ext Indirect Rx=Rx op [Ry@]

                // A = Rx
                // B = [Ry@]

                int aluop = (ximm & 0xf000) >> 12;
                int ry = (ximm & 0x0007) >> 0;
                int form = (ximm & 0x0018) >> 3;
                int rx = (ximm & 0x0e00) >> 9;

                switch (aluop)
                {
                    case 0x00: // add
                        // A += B
                        Print(stream, "(Extended group 4) %s += ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x01: // adc
                        // A += B, Carry
                        Print(stream, "(Extended group 4) %s += ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        Print(stream, ", carry");
                        break;

                    case 0x02: // sub
                        // A -= B
                        Print(stream, "(Extended group 4) %s -= ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x03: // sbc
                        // A -= B, Carry
                        Print(stream, "(Extended group 4) %s -= ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        Print(stream, ", carry");
                        break;

                    case 0x04: // cmp
                        // CMP A,B
                        Print(stream, "(Extended group 4) cmp %s, ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x06: // neg
                        // A = -B
                        Print(stream, "(Extended group 4) %s = -", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x08: // xor
                        // A ^= B
                        Print(stream, "(Extended group 4) %s ^= ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x09: // load
                        // A = B
                        Print(stream, "(Extended group 4) %s = ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0a: // or
                        // A |= B
                        Print(stream, "(Extended group 4) %s |= ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0b: // and
                        // A &= B
                        Print(stream, "(Extended group 4) %s &= ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0c: // test
                        // TEST A,B
                        Print(stream, "(Extended group 4) test %s, ", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0d: // store
                        // B = A
                        Print(stream, "(Extended group 4) ");
                        Print(stream, forms[form], extregs[ry]);
                        Print(stream, " = %s", extregs[rx]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 4) <INVALID Indirect Rx=Rx op [Ry@] form>");
                        break;
                }

                return len;
            }
            case 0x0a:
            case 0x0b:
            {
                // Ext DS_Indirect Rx=Rx op ds:[Ry@]

                // A = Rx
                // B = ds[Ry@]

                int aluop = (ximm & 0xf000) >> 12;
                int ry = (ximm & 0x0007) >> 0;
                int form = (ximm & 0x0018) >> 3;
                int rx = (ximm & 0x0e00) >> 9;

                switch (aluop)
                {
                    case 0x00: // add
                        // A += B
                        Print(stream, "(Extended group 5) %s += ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x01: // adc
                        // A += B, Carry
                        Print(stream, "(Extended group 5) %s += ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        Print(stream, ", carry");
                        break;

                    case 0x02: // sub
                        // A -= B
                        Print(stream, "(Extended group 5) %s -= ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x03: // sbc
                        // A -= B, Carry
                        Print(stream, "(Extended group 5) %s -= ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        Print(stream, ", carry");
                        break;

                    case 0x04: // cmp
                        // CMP A,B
                        Print(stream, "(Extended group 5) cmp %s, ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x06: // neg
                        // A = -B
                        Print(stream, "(Extended group 5) %s = -ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x08: // xor
                        // A ^= B
                        Print(stream, "(Extended group 5) %s ^= ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x09: // load
                        // A = B
                        Print(stream, "(Extended group 5) %s = ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0a: // or
                        // A |= B
                        Print(stream, "(Extended group 5) %s |= ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0b: // and
                        // A &= B
                        Print(stream, "(Extended group 5) %s &= ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0c: // test
                        // TEST A,B
                        Print(stream, "(Extended group 5) test %s, ds:", extregs[rx]);
                        Print(stream, forms[form], extregs[ry]);
                        break;

                    case 0x0d: // store
                        // B = A
                        Print(stream, "(Extended group 5) ds:");
                        Print(stream, forms[form], extregs[ry]);
                        Print(stream, " = %s", extregs[rx]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 5) <INVALID DS_Indirect Rx=Rx op ds:[Ry@] form>");
                        break;
                }

                return len;
            }
            case 0x18:
            case 0x19:
            case 0x1a:
            case 0x1b:
            {
                // Ext IM6 Rx=Rx op IM6

                int aluop = (ximm & 0xf000) >> 12;
                int rx = (ximm & 0x0e00) >> 9;
                int imm6 = (ximm & 0x003f) >> 0;

                // A = Rx
                // B = IM6

                switch (aluop)
                {
                    case 0x00: // add
                        // A += B
                        Print(stream, "(Extended group 6) %s += %02x", extregs[rx], imm6);
                        break;

                    case 0x01: // adc
                        // A += B, Carry
                        Print(stream, "(Extended group 6) %s += %02x, carry", extregs[rx], imm6);
                        break;

                    case 0x02: // sub
                        // A -= B
                        Print(stream, "(Extended group 6) %s -= %02x", extregs[rx], imm6);
                        break;

                    case 0x03: // sbc
                        // A -= B, Carry
                        Print(stream, "(Extended group 6) %s -= %02x, carry", extregs[rx], imm6);
                        break;

                    case 0x04: // cmp
                        // CMP A,B
                        Print(stream, "(Extended group 6) cmp %s, %02x", extregs[rx], imm6);
                        break;

                    case 0x06: // neg
                        // A = -B
                        Print(stream, "(Extended group 6) %s = -%02x", extregs[rx], imm6);
                        break;

                    case 0x08: // xor
                        // A ^= B
                        Print(stream, "(Extended group 6) %s ^= %02x", extregs[rx], imm6);
                        break;

                    case 0x09: // load
                        // A = B
                        Print(stream, "(Extended group 6) %s = %02x", extregs[rx], imm6);
                        break;

                    case 0x0a: // or
                        // A |= B
                        Print(stream, "(Extended group 6) %s |= %02x", extregs[rx], imm6);
                        break;

                    case 0x0b: // and
                        // A &= B
                        Print(stream, "(Extended group 6) %s &= %02x", extregs[rx], imm6);
                        break;

                    case 0x0c: // test
                        // TEST A,B
                        Print(stream, "(Extended group 6) test %s, %02x", extregs[rx], imm6);
                        break;

                    case 0x0d: // store,  B = A (invalid for this type)
                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 6) <INVALID IM6 Rx=Rx op IM6 form>");
                        break;
                }

                return len;
            }

            case 0x0c:
            case 0x0d:
            case 0x0e:
            case 0x0f:
            {
                // Ext Base+Disp6 Rx=Rx op [BP+IM6]

                // A = Rx
                // B = [BP+IM6]

                int aluop = (ximm & 0xf000) >> 12;
                int rx = (ximm & 0x0e00) >> 9;
                int imm6 = (ximm & 0x003f) >> 0;

                switch (aluop)
                {
                    case 0x00: // add
                        // A += B
                        Print(stream, "(Extended group 7) %s += [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x01: // adc
                        // A += B, Carry
                        Print(stream, "(Extended group 7) %s += [BP+%02x], carry", extregs[rx], imm6);
                        break;

                    case 0x02: // sub
                        // A -= B
                        Print(stream, "(Extended group 7) %s -= [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x03: // sbc
                        // A -= B, Carry
                        Print(stream, "(Extended group 7) %s -= [BP+%02x], carry", extregs[rx], imm6);
                        break;

                    case 0x04: // cmp
                        // CMP A,B
                        Print(stream, "(Extended group 7) cmp %s, [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x06: // neg
                        // A = -B
                        Print(stream, "(Extended group 7) %s = -[BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x08: // xor
                        // A ^= B
                        Print(stream, "(Extended group 7) %s ^= [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x09: // load
                        // A = B
                        Print(stream, "(Extended group 7) %s = [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x0a: // or
                        // A |= B
                        Print(stream, "(Extended group 7) %s |= [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x0b: // and
                        // A &= B
                        Print(stream, "(Extended group 7) %s &= [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x0c: // test
                        // TEST A,B
                        Print(stream, "(Extended group 7) test %s, [BP+%02x]", extregs[rx], imm6);
                        break;

                    case 0x0d: // store
                        // B = A
                        Print(stream, "(Extended group 7) [BP+%02x] = %s", imm6, extregs[rx]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 7) <INVALID Base+Disp6 Rx=Rx op [BP+IM6] form>");
                        break;
                }

                return len;
            }

            case 0x1c:
            case 0x1d:
            case 0x1e:
            case 0x1f:
            {
                // Ext A6 Rx=Rx op [A6]

                // A = Rx
                // B = [A6]

                int aluop = (ximm & 0xf000) >> 12;
                int rx = (ximm & 0x0e00) >> 9;
                int a6 = (ximm & 0x003f) >> 0;

                switch (aluop)
                {
                    case 0x00: // add
                        // A += B
                        Print(stream, "(Extended group 8) %s += [%02x]", extregs[rx], a6);
                        break;

                    case 0x01: // adc
                        // A += B, Carry
                        Print(stream, "(Extended group 8) %s += [%02x], carry", extregs[rx], a6);
                        break;

                    case 0x02: // sub
                        // A -= B
                        Print(stream, "(Extended group 8) %s -= [%02x]", extregs[rx], a6);
                        break;

                    case 0x03: // sbc
                        // A -= B, Carry
                        Print(stream, "(Extended group 8) %s -= [%02x], carry", extregs[rx], a6);
                        break;

                    case 0x04: // cmp
                        // CMP A,B
                        Print(stream, "(Extended group 8) cmp %s, [%02x]", extregs[rx], a6);
                        break;

                    case 0x06: // neg
                        // A = -B
                        Print(stream, "(Extended group 8) %s = -[%02x]", extregs[rx], a6);
                        break;

                    case 0x08: // xor
                        // A ^= B
                        Print(stream, "(Extended group 8) %s ^= [%02x]", extregs[rx], a6);
                        break;

                    case 0x09: // load
                        // A = B
                        Print(stream, "(Extended group 8) %s = [%02x]", extregs[rx], a6);
                        break;

                    case 0x0a: // or
                        // A |= B
                        Print(stream, "(Extended group 8) %s |= [%02x]", extregs[rx], a6);
                        break;

                    case 0x0b: // and
                        // A &= B
                        Print(stream, "(Extended group 8) %s &= [%02x]", extregs[rx], a6);
                        break;

                    case 0x0c: // test
                        // TEST A,B
                        Print(stream, "(Extended group 8) test %s, [%02x]", extregs[rx], a6);
                        break;

                    case 0x0d: // store
                        // B = A
                        Print(stream, "(Extended group 8) [%02x] = %s", a6, extregs[rx]);
                        break;

                    case 0x05: // invalid
                    case 0x07: // invalid
                    case 0x0e: // invalid
                    case 0x0f: // invalid
                        Print(stream, "(Extended group 8) <INVALID A6 Rx=Rx op [A6] form>");
                        break;
                }

                return len;
            }
        }

        Print(stream, "<UNKNOWN EXTENDED>");
        return len;
    }

    private static int BaseExxx(StringBuilder stream, int pc, int op, int ximm)
    {
        int len = 1;
        // several exxx opcodes have already been decoded as jumps by the time we get here
        Print(stream, "<DUNNO>");
        return len;
    }

    private static int disassemble_exxx_group(StringBuilder stream, int pc, int op, int ximm)
    {
        int len = 1;
        // several exxx opcodes have already been decoded as jumps by the time we get here

        //   Register BITOP  BITOP Rd,Rs            1 1 1 0   r r r 0   0 0 b b   0 r r r
        //   Register BITOP  BITOP Rd,offset        1 1 1 0   r r r 0   0 1 b b   o o o o
        //   Memory BITOP    BITOP [Rd], offset     1 1 1 0   r r r 1   1 0 b b   o o o o
        //   Memory BITOP    BITOP ds:[Rd], offset   1 1 1 0   r r r 1   1 1 b b   o o o o
        //   Memory BITOP    BITOP [Rd], Rs         1 1 1 0   r r r 1   0 0 b b   0 r r r
        //   Memory BITOP    BITOP ds:[Rd], Rs       1 1 1 0   r r r 1   0 1 b b   0 r r r

        if (((op & 0xf1c8) == 0xe000))
        {
            // Register BITOP  BITOP Rd,Rs
            int bitop = (op & 0x0030) >> 4;
            int rd = (op & 0x0e00) >> 9;
            int rs = (op & 0x0007) >> 0;
            Print(stream, "%s %s,%s", bitops[bitop], regs[rd], regs[rs]);
            return len;
        }
        else if (((op & 0xf1c0) == 0xe040))
        {
            // Register BITOP  BITOP Rd,offset
            int bitop = (op & 0x0030) >> 4;
            int rd = (op & 0x0e00) >> 9;
            int offset = (op & 0x000f) >> 0;
            Print(stream, "%s %s,%d", bitops[bitop], regs[rd], offset);
            return len;
        }
        else if (((op & 0xf1c0) == 0xe180))
        {
            // Memory BITOP    BITOP [Rd], offset
            int bitop = (op & 0x0030) >> 4;
            int rd = (op & 0x0e00) >> 9;
            int offset = (op & 0x000f) >> 0;
            Print(stream, "%s [%s],%d", bitops[bitop], regs[rd], offset);
            return len;
        }
        else if (((op & 0xf1c0) == 0xe1c0))
        {
            // Memory BITOP    BITOP ds:[Rd], offset
            int bitop = (op & 0x0030) >> 4;
            int rd = (op & 0x0e00) >> 9;
            int offset = (op & 0x000f) >> 0;
            Print(stream, "%s ds:[%s],%d", bitops[bitop], regs[rd], offset);
            return len;
        }
        else if (((op & 0xf1c8) == 0xe100))
        {
            // Memory BITOP    BITOP [Rd], Rs
            int bitop = (op & 0x0030) >> 4;
            int rd = (op & 0x0e00) >> 9;
            int rs = (op & 0x0007) >> 0;
            Print(stream, "%s [%s],%s", bitops[bitop], regs[rd], regs[rs]);
            return len;
        }
        else if (((op & 0xf1c8) == 0xe140))
        {
            // Memory BITOP    BITOP ds:[Rd], Rs
            int bitop = (op & 0x0030) >> 4;
            int rd = (op & 0x0e00) >> 9;
            int rs = (op & 0x0007) >> 0;
            Print(stream, "%s ds:[%s],%s", bitops[bitop], regs[rd], regs[rs]);
            return len;
        }
        else if (((op & 0xf1f8) == 0xe008))
        {
            // MUL operations
            // MUL      1 1 1 0*  r r r S*  0 0 0 0   1 r r r     (* = sign bit, fixed here)
            print_mul(stream, op); // MUL uu or MUL su (invalid?)
            return len;
        }
        else if (((op & 0xf180) == 0xe080))
        {
            // MULS     1 1 1 0*  r r r S*  1 s s s   s r r r    (* = sign bit, fixed here)

            // MULS uu or MULS su (invalid?)
            print_muls(stream, op);
            return len;
        }
        else if (((op & 0xf188) == 0xe108))
        {
            // 16 bit Shift    1 1 1 0   r r r 1   0 l l l   1 r r r
            int rd = (op & 0x0e00) >> 9;
            int shift = (op & 0x0070) >> 4;
            int rs = (op & 0x0007) >> 0;
            Print(stream, "%s = %s %s %s", regs[rd], regs[rd], lsft[shift], regs[rs]);
            return len;
        }

        Print(stream, "<DUNNO>");
        return len;
    }

    private static int disassemble_fxxx_000_group(StringBuilder stream, int pc, int op, int ximm)
    {
        //                          |   | |
        // DS16     1 1 1 1   1 1 1 0   0 0 i i   i i i i
        // DS Reg   1 1 1 1   - - - 0   0 0 1 0   w r r r
        // FR Reg   1 1 1 1   - - - 0   0 0 1 1   w r r r
        int len = 1;

        if (((op & 0xffc0) == 0xfe00) && m_iso >= 12)
        {
            int imm = op & 0x003f;
            Print(stream, "ds = %02x", imm);
            return len;
        }
        else if (((op & 0xf1f8) == 0xf020) && m_iso >= 12)
        {
            int r = op & 0x7;
            Print(stream, "%s = ds", regs[r]);
            return len;
        }
        else if (((op & 0xf1f8) == 0xf028) && m_iso >= 12)
        {
            int r = op & 0x7;
            Print(stream, "ds = %s", regs[r]);
            return len;
        }
        else if (((op & 0xf1f8) == 0xf030) && m_iso >= 12)
        {
            int r = op & 0x7;
            Print(stream, "%s = fr", regs[r]);
            return len;
        }
        else if (((op & 0xf1f8) == 0xf038) && m_iso >= 12)
        {
            int r = op & 0x7;
            Print(stream, "fr = %s", regs[r]);
            return len;
        }

        // everything else falls through to the multiply

        // signed * unsigned
        // MUL      1 1 1 1*  r r r 0*  0 0 0 0   1 r r r     (** = sign bits, fixed here)
        print_mul(stream, op); // MUL us
        return len;
    }

    private static int disassemble_fxxx_001_group(StringBuilder stream, int pc, int op, int ximm)
    {
        //                             |   | |
        // CALL16      1 1 1 1   - - 0 0   0 1 a a   a a a a   (+imm16)

        int len = 1;

        if ((op & 0xf3c0) == 0xf040)
        {
            len = 2;
            int opimm = op & 0x3f;
            Print(stream, "call %06x", (opimm << 16) | ximm);
            return len;
        }
        // MEM bitop   1 1 1 1   - D 1 0   0 1 b b   o o o o   (+imm16)   ( BITOP {ds:}[A16],offset )
        else if (((op & 0xf3c0) == 0xf240) && m_iso >= 20)
        {
            len = 2;
            int bitop = (op & 0x0030) >> 4;
            int offset = (op & 0x000f) >> 0;
            int d = (op & 0x0400) >> 10;

            if (d != 0)
            {
                Print(stream, "%s ds:[%04x],%d", bitops[bitop], ximm, offset);
            }
            else
            {
                Print(stream, "%s [%04x],%d", bitops[bitop], ximm, offset);
            }

            return len;
        }

        Print(stream, "<DUNNO>");
        return len;
    }

    private static int disassemble_fxxx_010_group(StringBuilder stream, int pc, int op, int ximm)
    {
        int len = 1;
        //                         |   | |
        // JMPF    1 1 1 1   1 1 1 0   1 0 a a   a a a a    (+imm16)

        if ((op & 0xffc0) == 0xfe80) // apparently 1.2 and above, but jak_capb needs it and otherwise seems 1.0 / 1.1?
        {
            len = 2;
            int opimm = op & 0x3f;
            Print(stream, "goto %06x", (opimm << 16) | ximm);
            return len;
        }

        // signed * unsigned  (size 16,1,2,3,4,5,6,7)
        // MULS    1 1 1 1*  r r r 0*  1 0*s s   s r r r    (1* = sign bit, 0* = sign bit 0* = upper size bit)

        // MULS us with upper size bit not set
        print_muls(stream, op);
        return len;
    }

    private static int disassemble_fxxx_011_group(StringBuilder stream, int pc, int op, int ximm)
    {
        int len = 1;
        //                         |   | |
        // JMPR    1 1 1 1   1 1 1 0   1 1 - -   - - - -
        if (((op & 0xffc0) == 0xfec0) && m_iso >= 12)
        {
            Print(stream, "goto mr");
            return len;
        }

        // signed * unsigned  (size 8,9,10,11,12,13,14,15)
        // MULS    1 1 1 1*  r r r 0*  1 1*s s   s r r r    (1* = sign bit, 0* = sign bit 1* = upper size bit)

        // MULS us with upper size bit set
        print_muls(stream, op);

        return len;
    }

    private static int disassemble_fxxx_100_group(StringBuilder stream, int pc, int op, int ximm)
    {
        int len = 1;
        //                          |   | |
        // signed * signed
        // MUL      1 1 1 1*  r r r 1*  0 0 0 0   1 r r r     (** = sign bits, fixed here)

        if ((op & 0xf1f8) == 0xf108)
        {
            print_mul(stream, op); // MUL ss
            return len;
        }

        Print(stream, "<DUNNO>");
        return len;
    }

    private static int disassemble_fxxx_101_group(StringBuilder stream, int pc, int op, int ximm)
    {
        // IRQ       1 1 1 1   - - - 1   0 1 0 0   1 0 0 I
        // FIRQ      1 1 1 1   - - - 1   0 1 0 0   1 1 F 0
        // FIR_MOV   1 1 1 1   - - - 1   0 1 0 0   0 1 0 f
        // Fraction  1 1 1 1   - - - 1   0 1 0 0   0 1 1 f
        // SECBANK   1 1 1 1   - - - 1   0 1 0 0   1 0 1 S
        // NESTMODE  1 1 1 1   - - - 1   0 1 0 0   1 1 N 1
        // CALLR     1 1 1 1   - - - 1   0 1 1 -   - 0 0 1
        // DIVS      1 1 1 1   - - - 1   0 1 1 -   - 0 1 0
        // DIVQ      1 1 1 1   - - - 1   0 1 1 -   - 0 1 1
        // EXP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 0

        int len = 1;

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
                Print(stream, "fraction off");
                return len;

            case 0xf147:
            case 0xf347:
            case 0xf547:
            case 0xf747:
            case 0xf947:
            case 0xfb47:
            case 0xfd47:
            case 0xff47:
                Print(stream, "fraction on");
                return len;

            case 0xf14a:
            case 0xf34a:
            case 0xf54a:
            case 0xf74a:
            case 0xf94a:
            case 0xfb4a:
            case 0xfd4a:
            case 0xff4a:
                Print(stream, "secbank off");
                return len;

            case 0xf14b:
            case 0xf34b:
            case 0xf54b:
            case 0xf74b:
            case 0xf94b:
            case 0xfb4b:
            case 0xfd4b:
            case 0xff4b:
                Print(stream, "secbank on");
                return len;

            case 0xf14d:
            case 0xf34d:
            case 0xf54d:
            case 0xf74d:
            case 0xf94d:
            case 0xfb4d:
            case 0xfd4d:
            case 0xff4d:
                Print(stream, "irqnest off");
                return len;

            case 0xf14f:
            case 0xf34f:
            case 0xf54f:
            case 0xf74f:
            case 0xf94f:
            case 0xfb4f:
            case 0xfd4f:
            case 0xff4f:
                Print(stream, "irqnest on");
                return len;

            case 0xf144:
            case 0xf344:
            case 0xf544:
            case 0xf744:
            case 0xf944:
            case 0xfb44:
            case 0xfd44:
            case 0xff44:
                Print(stream, "fir_mov on");
                return len;

            case 0xf145:
            case 0xf345:
            case 0xf545:
            case 0xf745:
            case 0xf945:
            case 0xfb45:
            case 0xfd45:
            case 0xff45:
                Print(stream, "fir_mov off");
                return len;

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
                Print(stream, "call mr");
                return len;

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
                Print(stream, "divs mr, r2");
                return len;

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
                Print(stream, "divq mr, r2");
                return len;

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
                Print(stream, "r2 = exp r4");
                return len;


            default:
                return BaseFxxx101(stream, pc, op, ximm);
        }
    }


    private static int BaseFxxx101(StringBuilder stream, int pc, int op, int ximm)
    {
        //                           |   | |
        // INT SET   1 1 1 1   - - - 1   0 1 0 0   0 0 F I
        // BREAK     1 1 1 1   - - - 1   0 1 1 -   - 0 0 0
        // NOP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 1

        int len = 1;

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
                Print(stream, "int off");
                return len;

            case 0xf141:
            case 0xf341:
            case 0xf541:
            case 0xf741:
            case 0xf941:
            case 0xfb41:
            case 0xfd41:
            case 0xff41:
                Print(stream, "int irq");
                return len;

            case 0xf142:
            case 0xf342:
            case 0xf542:
            case 0xf742:
            case 0xf942:
            case 0xfb42:
            case 0xfd42:
            case 0xff42:
                Print(stream, "int fiq");
                return len;

            case 0xf143:
            case 0xf343:
            case 0xf543:
            case 0xf743:
            case 0xf943:
            case 0xfb43:
            case 0xfd43:
            case 0xff43:
                Print(stream, "int fiq,irq");
                return len;

            case 0xf144:
            case 0xf344:
            case 0xf544:
            case 0xf744:
            case 0xf944:
            case 0xfb44:
            case 0xfd44:
            case 0xff44:
                Print(stream, "fir_mov on");
                return len;

            case 0xf145:
            case 0xf345:
            case 0xf545:
            case 0xf745:
            case 0xf945:
            case 0xfb45:
            case 0xfd45:
            case 0xff45:
                Print(stream, "fir_mov off");
                return len;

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
                Print(stream, "break");
                return len;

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
                Print(stream, "nop");
                return len;

            // these are in code that otherwise seems like ISA1.0 / 1.1 (jak_disf for example) but spec says it's only in ISA 1.2?
            case 0xf148:
            case 0xf348:
            case 0xf548:
            case 0xf748:
            case 0xf948:
            case 0xfb48:
            case 0xfd48:
            case 0xff48:
                Print(stream, "irq off");
                return len;

            case 0xf149:
            case 0xf349:
            case 0xf549:
            case 0xf749:
            case 0xf949:
            case 0xfb49:
            case 0xfd49:
            case 0xff49:
                Print(stream, "irq on");
                return len;

            case 0xf14c:
            case 0xf34c:
            case 0xf54c:
            case 0xf74c:
            case 0xf94c:
            case 0xfb4c:
            case 0xfd4c:
            case 0xff4c:
                Print(stream, "fiq off");
                return len;

            case 0xf14e:
            case 0xf34e:
            case 0xf54e:
            case 0xf74e:
            case 0xf94e:
            case 0xfb4e:
            case 0xfd4e:
            case 0xff4e:
                Print(stream, "fiq on");
                return len;

            default:
                Print(stream, "<UNDEFINED>");
                return len;
        }
    }

    private static int disassemble_fxxx_110_group(StringBuilder stream, int pc, int op, int ximm,
        Func<uint, ushort> opcodes)
    {
        //                         |   | |

        // some sources say this is FFc0, but smartfp clearly uses ff80
        // EXTOP   1 1 1 1   1 1 1 1   1 0 0 0   0 0 0 0    (+16 bit imm)
        if ((op == 0xff80) && m_iso >= 20)
        {
            return disassemble_extended_group(stream, pc, op, ximm, opcodes);
        }

        int len = 1;
        //                         |   | |
        // signed * signed  (size 16,1,2,3,4,5,6,7)
        // MULS    1 1 1 1*  r r r 1*  1 0*s s   s r r r    (1* = sign bit, 1* = sign bit 0* = upper size bit)

        // MULS ss with upper size bit not set
        print_muls(stream, op);
        return len;
    }

    private static int disassemble_fxxx_111_group(StringBuilder stream, int pc, int op, int ximm, Func<uint, ushort> opcodes)
    {
        int len = 1;

        // signed * signed  (size 8,9,10,11,12,13,14,15)
        // MULS    1 1 1 1*  r r r 1*  1 1*s s   s r r r    (1* = sign bit, 1* = sign bit 1* = upper size bit)

        // MULS ss with upper size bit set.
        print_muls(stream, op);
        return len;
    }

    private static int disassemble_fxxx_group(StringBuilder stream, int pc, int op, int ximm,
        Func<uint, ushort> opcodes)
    {
        int len = 1;

        switch ((op & 0x01c0) >> 6)
        {
            case 0x0:
                return disassemble_fxxx_000_group(stream, pc, op, ximm);

            case 0x1:
                return disassemble_fxxx_001_group(stream, pc, op, ximm);

            case 0x2:
                return disassemble_fxxx_010_group(stream, pc, op, ximm);

            case 0x3:
                return disassemble_fxxx_011_group(stream, pc, op, ximm);

            case 0x4:
                return disassemble_fxxx_100_group(stream, pc, op, ximm);

            case 0x5:
                return disassemble_fxxx_101_group(stream, pc, op, ximm);

            case 0x6:
                return disassemble_fxxx_110_group(stream, pc, op, ximm, opcodes);

            case 0x7:
                return disassemble_fxxx_111_group(stream, pc, op, ximm, opcodes);

        }

        return len;
    }

    private static readonly string[] jumps =
    {
        "jb", "jae", "jge", "jl", "jne", "je", "jpl", "jmi",
        "jbe", "ja", "jle", "jg", "jvc", "jvs", "jmp", "<inv>"
    };

    private static int disassemble_jumps(StringBuilder stream, int pc, int op)
    {
        int len = 1;
        int op0 = (op >> 12) & 15;
        int op1 = (op >> 6) & 7;
        int opimm = op & 0x3f;

        if (op1 == 0)
        {
            Print(stream, "%s %04x", jumps[op0], pc + 1 + opimm);
            return len;
        }
        else if (op1 == 1)
        {
            Print(stream, "%s %04x", jumps[op0], pc + 1 - opimm);
            return len;
        }

        return len;
    }

    private static int disassemble_remaining(StringBuilder stream, int pc, int op, int ximm, Func<uint, ushort> opcodes)
    {
        int len = 1;
        int op0 = (op >> 12);
        int opA = (op >> 9) & 7;
        int op1 = (op >> 6) & 7;
        int opN = (op >> 3) & 7;
        int opB = op & 7;
        int opimm = op & 63;

        switch ((op1 << 4) | op0)
        {
            case 0x05:
            case 0x15:
            case 0x25:
            case 0x35:
            case 0x45:
            case 0x55:
            case 0x65:
            case 0x75:
            case 0x85:
            case 0x95:
            case 0xa5:
            case 0xb5:
            case 0xc5:
            case 0xd5:
            case 0x07:
            case 0x17:
            case 0x27:
            case 0x37:
            case 0x47:
            case 0x57:
            case 0x67:
            case 0x77:
            case 0x87:
            case 0x97:
            case 0xa7:
            case 0xb7:
            case 0xc7:
            case 0xd7:
            case 0x1d:
            case 0x5d:
            case 0x6d:
            case 0x20:
            case 0x21:
            case 0x22:
            case 0x23:
            case 0x24:
            case 0x26:
            case 0x28:
            case 0x2a:
            case 0x2b:
            case 0x2c:
                Print(stream, "<BAD>");
                return len;


            // alu, base+displacement
            case 0x00:
            case 0x01:
            case 0x02:
            case 0x03:
            case 0x04:
            case 0x06:
            case 0x08:
            case 0x09:
            case 0x0a:
            case 0x0b:
            case 0x0c:
                print_alu_op_start(stream, op0, opA);
                Print(stream, "[bp+%02x]", opimm);
                print_alu_op_end(stream, op0);
                return len;
            case 0x0d:
                Print(stream, "[bp+%02x] = %s", opimm, regs[opA]);
                return len;


            // alu, 6-bit immediate
            case 0x10:
            case 0x11:
            case 0x12:
            case 0x13:
            case 0x14:
            case 0x16:
            case 0x18:
            case 0x19:
            case 0x1a:
            case 0x1b:
            case 0x1c:
                print_alu_op_start(stream, op0, opA);
                Print(stream, "%02x", opimm);
                print_alu_op_end(stream, op0);
                return len;


            // pop insns
            case 0x29:
                if (op == 0x9a90)
                {
                    Print(stream, "retf");
                }
                else if (op == 0x9a98)
                {
                    Print(stream, "reti");
                }
                else if (opA + 1 < 8 && opA + opN < 8)
                {
                    Print(stream, "pop %s, %s from [%s]",
                        regs[opA + 1], regs[opA + opN], regs[opB]);
                }
                else
                {
                    Print(stream, "<BAD>");
                }

                return len;


            // push insns
            case 0x2d:
                if (opA + 1 >= opN && opA < opN + 7)
                {
                    Print(stream, "push %s, %s to [%s]",
                        regs[opA + 1 - opN], regs[opA], regs[opB]);
                }
                else
                {
                    Print(stream, "<BAD>");
                }

                return len;


            // alu, indirect memory
            case 0x30:
            case 0x31:
            case 0x32:
            case 0x33:
            case 0x34:
            case 0x36:
            case 0x38:
            case 0x39:
            case 0x3a:
            case 0x3b:
            case 0x3c:
                print_alu_op_start(stream, op0, opA);
                print_indirect_op(stream, opN, opB);
                print_alu_op_end(stream, op0);
                return len;
            case 0x3d:
                print_indirect_op(stream, opN, opB);
                Print(stream, " = %s", regs[opA]);
                return len;


            case 0x40:
            case 0x41:
            case 0x42:
            case 0x43:
            case 0x44:
            case 0x46:
            case 0x48:
            case 0x49:
            case 0x4a:
            case 0x4b:
            case 0x4c:
                switch (opN)
                {
                    // alu, register
                    case 0:
                        print_alu_op_start(stream, op0, opA);
                        Print(stream, "%s", regs[opB]);
                        print_alu_op_end(stream, op0);
                        return len;

                    // alu, 16-bit immediate
                    case 1:
                        // TaiKee Guitar has this with op0 == 9
                        if ((op0 == 4 || op0 == 12 || op0 == 6 /*|| op0 == 9*/) && opA != opB)
                        {
                            Print(stream, "<BAD>");
                            return len;
                        }

                        if (op0 != 4 && op0 != 12)
                        {
                            Print(stream, "%s = ", regs[opA]);
                        }

                        print_alu_op3(stream, op0, opB);
                        len = 2;
                        Print(stream, "%04x", ximm);
                        print_alu_op_end(stream, op0);
                        return len;

                    // alu, direct memory
                    case 2:
                        // TaiKee Guitar has this with op0 == 9

                        // 4 is cmp, 12 is tst, 6 is neg, 9 is load (all ops that only use one param)
                        if ((op0 == 4 || op0 == 12 || op0 == 6 /*|| op0 == 9*/) && opA != opB)
                        {
                            Print(stream, "<BAD>");
                            return len;
                        }

                        if (op0 != 4 && op0 != 12) // 4 is cmp, 12 is tst
                        {
                            Print(stream, "%s = ", regs[opA]);
                        }

                        print_alu_op3(stream, op0, opB);
                        len = 2;
                        Print(stream, "[%04x]", ximm);
                        print_alu_op_end(stream, op0);
                        return len;

                    // alu, direct memory
                    case 3:
                        if (op0 == 4 || op0 == 12)
                        {
                            Print(stream, "<BAD>");
                            return len;
                        }

                        if ((op0 == 6 || op0 == 9) && opA != opB)
                        {
                            Print(stream, "<BAD>");
                            return len;
                        }

                        len = 2;
                        Print(stream, "[%04x] = ", ximm);
                        print_alu_op3(stream, op0, opB);
                        Print(stream, "%s", regs[opA]);
                        print_alu_op_end(stream, op0);
                        return len;

                    // alu, with shift
                    default:
                        print_alu_op_start(stream, op0, opA);
                        Print(stream, "%s asr %x", regs[opB], (opN & 3) + 1);
                        print_alu_op_end(stream, op0);
                        return len;
                }

            case 0x4d:
                switch (opN)
                {
                    // alu, direct memory
                    case 3:
                        if (opA != opB)
                        {
                            Print(stream, "<BAD>");
                            return len;
                        }

                        len = 2;
                        Print(stream, "[%04x] = %s", ximm, regs[opB]);
                        return len;
                    default:
                        Print(stream, "<BAD>");
                        return len;
                }


            // alu, with shift
            case 0x50:
            case 0x51:
            case 0x52:
            case 0x53:
            case 0x54:
            case 0x56:
            case 0x58:
            case 0x59:
            case 0x5a:
            case 0x5b:
            case 0x5c:
                print_alu_op_start(stream, op0, opA);
                if ((opN & 4) == 0)
                {
                    Print(stream, "%s lsl %x", regs[opB], (opN & 3) + 1);
                }
                else
                {
                    Print(stream, "%s lsr %x", regs[opB], (opN & 3) + 1);
                }

                print_alu_op_end(stream, op0);
                return len;


            // alu, with shift
            case 0x60:
            case 0x61:
            case 0x62:
            case 0x63:
            case 0x64:
            case 0x66:
            case 0x68:
            case 0x69:
            case 0x6a:
            case 0x6b:
            case 0x6c:
                print_alu_op_start(stream, op0, opA);
                if ((opN & 4) == 0)
                {
                    Print(stream, "%s rol %x", regs[opB], (opN & 3) + 1);
                }
                else
                {
                    Print(stream, "%s ror %x", regs[opB], (opN & 3) + 1);
                }

                print_alu_op_end(stream, op0);
                return len;


            // alu, direct memory
            case 0x70:
            case 0x71:
            case 0x72:
            case 0x73:
            case 0x74:
            case 0x76:
            case 0x78:
            case 0x79:
            case 0x7a:
            case 0x7b:
            case 0x7c:
                print_alu_op_start(stream, op0, opA);
                Print(stream, "[%02x]", opimm);
                print_alu_op_end(stream, op0);
                return len;
            case 0x7d:
                Print(stream, "[%02x] = %s", opimm, regs[opA]);
                return len;

            default:
                Print(stream, "<UNHANDLED>");
                return len;
        }
    }

}
