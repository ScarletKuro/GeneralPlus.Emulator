// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>
/// The base ALU instructions, opcode groups 0–13: the operation in bits 15..12,
/// register A in bits 11..9, the addressing mode in bits 8..6, then N and
/// register B (or a 6-bit operand).
/// </summary>
public static partial class UnspDisassembler
{
    private const int Compare = 4;
    private const int Negate = 6;
    private const int Load = 9;
    private const int Test = 12;
    private const int Store = 13;

    // Two-operand forms "A op= operand" by ALU operation; 5 and 7 are invalid.
    private static readonly string[] AluAssignments =
    [
        "{0} += ", "{0} += ", "{0} -= ", "{0} -= ", "cmp {0}, ", "<BAD>", "{0} =- ", "<BAD>",
        "{0} ^= ", "{0} = ", "{0} |= ", "{0} &= ", "test {0}, ", "store", "<BAD>", "<BAD>"
    ];

    // The left side of three-operand forms "A = B op operand" by ALU operation.
    private static readonly string[] AluExpressions =
    [
        "{0} + ", "{0} + ", "{0} - ", "{0} - ", "cmp {0}, ", "<BAD>", "-", "<BAD>",
        "{0} ^ ", "", "{0} | ", "{0} & ", "test {0}, ", "store", "<BAD>", "<BAD>"
    ];

    // Indirect addressing by N bits 1..0; N bit 2 adds the ds: prefix.
    private static readonly string[] IndirectForms = ["[{0}]", "[{0}--]", "[{0}++]", "[++{0}]"];

    private static int DecodeAlu(Output output, int op, int ximm)
    {
        int operation = op >> 12;
        int registerA = (op >> 9) & 7;
        int mode = (op >> 6) & 7;
        int n = (op >> 3) & 7;
        int registerB = op & 7;
        int immediate = op & 0x3f;
        if (operation is 5 or 7)
        {
            output.Append("<BAD>");
            // Undefined operations still take their operand word.
            return mode == 4 && n is >= 1 and <= 3 ? 2 : 1;
        }
        bool store = operation == Store;
        switch (mode)
        {
            case 0:
                output.Append(store
                    ? $"[bp+{Hex(immediate, 2)}] = {Register(registerA)}"
                    : AluAssignment(operation, registerA, $"[bp+{Hex(immediate, 2)}]"));
                return 1;
            case 1:
                output.Append(store ? "<BAD>" : AluAssignment(operation, registerA, Hex(immediate, 2)));
                return 1;
            case 2:
                output.Append(operation switch
                {
                    Load => Pop(op, registerA, n, registerB),
                    Store => Push(registerA, n, registerB),
                    _ => "<BAD>"
                });
                return 1;
            case 3:
                output.Append(store
                    ? $"{Indirect(n, registerB)} = {Register(registerA)}"
                    : AluAssignment(operation, registerA, Indirect(n, registerB)));
                return 1;
            case 4:
                return store ? DecodeWordStore(output, n, registerB, ximm) : DecodeRegisterMode(output, operation, registerA, n, registerB, ximm);
            case 5:
                output.Append(store ? "<BAD>" : AluAssignment(operation, registerA, Shifted(registerB, (n & 4) == 0 ? "lsl" : "lsr", n)));
                return 1;
            case 6:
                output.Append(store ? "<BAD>" : AluAssignment(operation, registerA, Shifted(registerB, (n & 4) == 0 ? "rol" : "ror", n)));
                return 1;
            default:
                output.Append(store
                    ? $"[{Hex(immediate, 2)}] = {Register(registerA)}"
                    : AluAssignment(operation, registerA, $"[{Hex(immediate, 2)}]"));
                if (store)
                {
                    output.Writes(immediate);
                }
                else
                {
                    output.Reads(immediate);
                }
                return 1;
        }
    }

    /// <summary>Mode 4: a register operand, a 16-bit immediate or address in the next word, or an arithmetic shift.</summary>
    private static int DecodeRegisterMode(Output output, int operation, int registerA, int n, int registerB, int ximm)
    {
        bool assigns = operation is not (Compare or Test);
        switch (n)
        {
            case 0:
                output.Append(AluAssignment(operation, registerA, Register(registerB)));
                return 1;
            case 1:
            case 2:
                string operand = n == 1 ? Hex(ximm, 4) : $"[{Hex(ximm, 4)}]";
                if (n == 1)
                {
                    output.Number = (ushort)ximm;
                }
                else
                {
                    output.Reads(ximm);
                }
                output.Append((assigns ? $"{Register(registerA)} = " : "") + AluExpression(operation, registerB) + operand + Carry(operation));
                return 2;
            case 3:
                output.Append((assigns ? $"[{Hex(ximm, 4)}] = " : "") + AluExpression(operation, registerB) + Register(registerA) + Carry(operation));
                if (assigns)
                {
                    output.Writes(ximm);
                }
                return 2;
            default:
                output.Append(AluAssignment(operation, registerA, $"{Register(registerB)} asr {Hex((n & 3) + 1)}"));
                return 1;
        }
    }

    /// <summary>Store in mode 4: "[A16] = B". Assemblers name the register in both fields; the CPU stores B.</summary>
    private static int DecodeWordStore(Output output, int n, int registerB, int ximm)
    {
        switch (n)
        {
            case 1:
                output.Append("<BAD>");
                return 2;
            case 2:
            case 3:
                output.Append($"[{Hex(ximm, 4)}] = {Register(registerB)}");
                output.Writes(ximm);
                return 2;
            default:
                output.Append("<BAD>");
                return 1;
        }
    }

    /// <summary>POP: registers A + 1 through A + N from the stack at B; RETF and RETI are its PC forms.</summary>
    private static string Pop(int op, int registerA, int n, int registerB)
    {
        if (op == 0x9a90)
        {
            return "retf";
        }
        if (op == InterruptReturn)
        {
            return "reti";
        }
        return n > 0 && registerA + n < 8
            ? $"pop {Register(registerA + 1)}, {Register(registerA + n)} from [{Register(registerB)}]"
            : "<BAD>";
    }

    /// <summary>PUSH: registers A + 1 - N through A to the stack at B.</summary>
    private static string Push(int registerA, int n, int registerB)
    {
        return n > 0 && registerA + 1 >= n
            ? $"push {Register(registerA + 1 - n)}, {Register(registerA)} to [{Register(registerB)}]"
            : "<BAD>";
    }

    private static string AluAssignment(int operation, int registerA, string operand)
    {
        return string.Format(null, AluAssignments[operation], Register(registerA)) + operand + Carry(operation);
    }

    private static string AluExpression(int operation, int registerB)
    {
        return string.Format(null, AluExpressions[operation], Register(registerB));
    }

    /// <summary>ADC and SBC add the carry.</summary>
    private static string Carry(int operation)
    {
        return operation is 1 or 3 ? ", carry" : "";
    }

    private static string Indirect(int n, int register)
    {
        return ((n & 4) != 0 ? "ds:" : "") + string.Format(null, IndirectForms[n & 3], Register(register));
    }

    private static string Shifted(int register, string shift, int n)
    {
        return $"{Register(register)} {shift} {Hex((n & 3) + 1)}";
    }
}
