// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>
/// Opcode group 15, split by bits 8..6: segment and flag registers, far calls
/// and jumps, control instructions, the extended-group prefix and the
/// signed multiplies.
/// </summary>
public static partial class UnspDisassembler
{
    // Control instructions 1 1 1 1 - - - 1 0 1 0 0 x x x x, by the low four bits.
    private static readonly string[] Controls =
    [
        "int off", "int irq", "int fiq", "int fiq,irq", "fir_mov on", "fir_mov off", "fraction off", "fraction on",
        "irq off", "irq on", "secbank off", "secbank on", "fiq off", "irqnest off", "fiq on", "irqnest on"
    ];

    // Instructions 1 1 1 1 - - - 1 0 1 1 - - x x x, by the low three bits.
    private static readonly string[] Operations =
    [
        "break", "call mr", "divs mr, r2", "divq mr, r2", "r2 = exp r4", "nop", "<UNDEFINED>", "<UNDEFINED>"
    ];

    private static int DecodeFxxx(Output output, int pc, int op, int ximm, Func<uint, ushort> read)
    {
        switch ((op >> 6) & 7)
        {
            case 0:
                output.Append(SegmentRegisters(op));
                return 1;
            case 1:
                return DecodeFarCall(output, op, ximm);
            case 2:
                // JMPF    1 1 1 1   1 1 1 0   1 0 a a   a a a a   (+imm16)
                if ((op & 0xffc0) == 0xfe80)
                {
                    int target = ((op & 0x3f) << 16) | ximm;
                    output.Append($"goto {Hex(target, 6)}");
                    output.Target = (uint)target;
                    return 2;
                }
                output.Append(MultiplyAccumulate(op));
                return 1;
            case 3:
                // JMPR    1 1 1 1   1 1 1 0   1 1 - -   - - - -
                output.Append((op & 0xffc0) == 0xfec0 ? "goto mr" : MultiplyAccumulate(op));
                return 1;
            case 4:
                output.Append((op & 0xf1f8) == 0xf108 ? Multiply(op) : "<DUNNO>");
                return 1;
            case 5:
                output.Append(Control(op));
                return 1;
            case 6:
                // Some sources say FFC0, but software uses FF80 as the extended prefix.
                if (op == ExtendedPrefix)
                {
                    return DecodeExtended(output, pc, ximm, read);
                }
                output.Append(MultiplyAccumulate(op));
                return 1;
            default:
                output.Append(MultiplyAccumulate(op));
                return 1;
        }
    }

    //   DS16      1 1 1 1   1 1 1 0   0 0 i i   i i i i
    //   DS Reg    1 1 1 1   - - - 0   0 0 1 0   w r r r
    //   FR Reg    1 1 1 1   - - - 0   0 0 1 1   w r r r
    // Everything else in this group is an unsigned-by-signed MUL.
    private static string SegmentRegisters(int op)
    {
        string register = Register(op & 7);
        return op switch
        {
            _ when (op & 0xffc0) == 0xfe00 => $"ds = {Hex(op & 0x3f, 2)}",
            _ when (op & 0xf1f8) == 0xf020 => $"{register} = ds",
            _ when (op & 0xf1f8) == 0xf028 => $"ds = {register}",
            _ when (op & 0xf1f8) == 0xf030 => $"{register} = fr",
            _ when (op & 0xf1f8) == 0xf038 => $"fr = {register}",
            _ => Multiply(op)
        };
    }

    //   CALL16    1 1 1 1   - - 0 0   0 1 a a   a a a a   (+imm16)
    //   MEM BITOP 1 1 1 1   - D 1 0   0 1 b b   o o o o   (+imm16), BITOP {ds:}[A16],offset
    private static int DecodeFarCall(Output output, int op, int ximm)
    {
        if ((op & 0xf3c0) == 0xf040)
        {
            int target = ((op & 0x3f) << 16) | ximm;
            output.Append($"call {Hex(target, 6)}");
            output.Target = (uint)target;
            return 2;
        }
        if ((op & 0xf3c0) == 0xf240)
        {
            string segment = (op & 0x0400) != 0 ? "ds:" : "";
            output.Append($"{BitOperations[(op >> 4) & 3]} {segment}[{Hex(ximm, 4)}],{Decimal(op & 0xf)}");
            if (segment.Length == 0)
            {
                // The first bit operation only tests.
                if ((op & 0x30) == 0)
                {
                    output.Reads(ximm);
                }
                else
                {
                    output.Modifies(ximm);
                }
            }
            return 2;
        }
        output.Append("<DUNNO>");
        return 1;
    }

    //   INT SET   1 1 1 1   - - - 1   0 1 0 0   0 0 F I
    //   FIR_MOV   1 1 1 1   - - - 1   0 1 0 0   0 1 0 f
    //   Fraction  1 1 1 1   - - - 1   0 1 0 0   0 1 1 f
    //   IRQ       1 1 1 1   - - - 1   0 1 0 0   1 0 0 I
    //   SECBANK   1 1 1 1   - - - 1   0 1 0 0   1 0 1 S
    //   FIRQ      1 1 1 1   - - - 1   0 1 0 0   1 1 F 0
    //   NESTMODE  1 1 1 1   - - - 1   0 1 0 0   1 1 N 1
    //   BREAK     1 1 1 1   - - - 1   0 1 1 -   - 0 0 0
    //   CALLR     1 1 1 1   - - - 1   0 1 1 -   - 0 0 1
    //   DIVS      1 1 1 1   - - - 1   0 1 1 -   - 0 1 0
    //   DIVQ      1 1 1 1   - - - 1   0 1 1 -   - 0 1 1
    //   EXP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 0
    //   NOP       1 1 1 1   - - - 1   0 1 1 -   - 1 0 1
    private static string Control(int op)
    {
        int low = op & 0x3f;
        if (low < 0x10)
        {
            return Controls[low];
        }
        return low < 0x20 ? "<UNDEFINED>" : Operations[op & 7];
    }
}
