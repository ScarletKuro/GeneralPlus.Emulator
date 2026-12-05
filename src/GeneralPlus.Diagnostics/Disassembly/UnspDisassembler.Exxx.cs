// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>
/// Opcode group 14 (jumps already taken out): bit operations, unsigned
/// multiplies and 16-bit shifts, plus the multiplies shared with group 15.
/// </summary>
public static partial class UnspDisassembler
{
    private static readonly string[] BitOperations = ["tstb", "setb", "clrb", "invb"];
    private static readonly string[] SignModes = ["uu", "us", "su?", "ss"];
    private static readonly string[] Shifts = ["asr", "asror", "lsl", "lslor", "lsr", "lsror", "rol", "ror"];

    //   BITOP Rd,Rs            1 1 1 0   r r r 0   0 0 b b   0 r r r
    //   BITOP Rd,offset        1 1 1 0   r r r 0   0 1 b b   o o o o
    //   BITOP [Rd],offset      1 1 1 0   r r r 1   1 0 b b   o o o o
    //   BITOP ds:[Rd],offset   1 1 1 0   r r r 1   1 1 b b   o o o o
    //   BITOP [Rd],Rs          1 1 1 0   r r r 1   0 0 b b   0 r r r
    //   BITOP ds:[Rd],Rs       1 1 1 0   r r r 1   0 1 b b   0 r r r
    //   MUL                    1 1 1 0   r r r S   0 0 0 0   1 r r r
    //   MULS                   1 1 1 0   r r r S   1 s s s   s r r r
    //   16-bit shift           1 1 1 0   r r r 1   0 l l l   1 r r r
    private static int DecodeExxx(Output output, int op)
    {
        string bitOperation = BitOperations[(op >> 4) & 3];
        string rd = Register((op >> 9) & 7);
        string rs = Register(op & 7);
        string offset = Decimal(op & 0xf);
        output.Append(op switch
        {
            _ when (op & 0xf1c8) == 0xe000 => $"{bitOperation} {rd},{rs}",
            _ when (op & 0xf1c0) == 0xe040 => $"{bitOperation} {rd},{offset}",
            _ when (op & 0xf1c0) == 0xe180 => $"{bitOperation} [{rd}],{offset}",
            _ when (op & 0xf1c0) == 0xe1c0 => $"{bitOperation} ds:[{rd}],{offset}",
            _ when (op & 0xf1c8) == 0xe100 => $"{bitOperation} [{rd}],{rs}",
            _ when (op & 0xf1c8) == 0xe140 => $"{bitOperation} ds:[{rd}],{rs}",
            _ when (op & 0xf1f8) == 0xe008 => Multiply(op),
            _ when (op & 0xf180) == 0xe080 => MultiplyAccumulate(op),
            _ when (op & 0xf188) == 0xe108 => $"{rd} = {rd} {Shifts[(op >> 4) & 7]} {rs}",
            _ => "<DUNNO>"
        });
        return 1;
    }

    /// <summary>MUL: MR = Rd * Rs, with signedness from bits 12 (Rs) and 8 (Rd).</summary>
    private static string Multiply(int op)
    {
        return $"MR = {Register((op >> 9) & 7)}*{Register(op & 7)}, {SignMode(op)}";
    }

    /// <summary>MULS: MR accumulates [Rd] * [Rs] over 1–16 word pairs (0 meaning 16) from bits 6..3.</summary>
    private static string MultiplyAccumulate(int op)
    {
        int size = (op >> 3) & 0xf;
        return $"MR = [{Register((op >> 9) & 7)}]*[{Register(op & 7)}], {SignMode(op)}, {Decimal(size == 0 ? 16 : size)}";
    }

    private static string SignMode(int op)
    {
        return SignModes[(((op >> 8) & 1) << 1) | ((op >> 12) & 1)];
    }
}
