// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics.Disassembly;

/// <summary>
/// The µ'nSP 2.0 extended group: prefix FF80, then a second word whose bits
/// 8..4 select the form and bits 15..12 the ALU operation, reaching R8–R15.
/// Three-operand forms take a 16-bit immediate or address as a third word.
/// </summary>
public static partial class UnspDisassembler
{
    private static int DecodeExtended(Output output, int pc, int ximm, Func<uint, ushort> read)
    {
        int operation = (ximm >> 12) & 0xf;
        // Ra and Rb with bit 3 selecting R8–R15; Rx and Ry are always R8–R15.
        string ra = AnyRegister(((ximm >> 9) & 7) | ((ximm >> 5) & 8));
        string rb = AnyRegister(ximm & 0xf);
        string rx = ExtendedRegisters[(ximm >> 9) & 7];
        string indirect = string.Format(null, IndirectForms[(ximm >> 3) & 3], ExtendedRegisters[ximm & 7]);
        string imm6 = Hex(ximm & 0x3f, 2);
        ushort third = read((uint)(pc + 2));
        string imm16 = Hex(third, 4);
        bool valid = operation is not (5 or 7 or 14 or 15);
        switch ((ximm >> 4) & 0x1f)
        {
            case 0x00:
            case 0x10:
                output.Append("(Extended group 0) " + Assignment(operation, ra, operation == Store ? $"[{ra}]" : rb, store: true, "<INVALID Ra = Ra op Rb form>"));
                return 2;
            case 0x02:
                output.Append(ExtendedPushPop(ximm));
                return 2;
            case 0x04:
            case 0x14:
                output.Append("(Extended group 1) " + Expression(operation, ra, rb, imm16, store: null, "<INVALID Ra=Rb op IMM16 form>"));
                output.Number = valid && operation != Store ? third : null;
                return 3;
            case 0x06:
            case 0x16:
                output.Append("(Extended group 2) " + Expression(operation, ra, rb, $"[{imm16}]", store: $"[{imm16}] = {rb}",
                    "<INVALID Ra = Rb op [A16] form>"));
                if (operation == Store)
                {
                    output.Writes(third);
                }
                else if (valid)
                {
                    output.Reads(third);
                }
                return 3;
            case 0x07:
            case 0x17:
                output.Append("(Extended group 3) " + Expression(operation, $"[{imm16}]", rb, ra, store: $"[{imm16}] = {rb}",
                    "<INVALID [A16] = Ra op Rb form>"));
                if (valid && operation is not (Compare or Test))
                {
                    output.Writes(third);
                }
                return 3;
            case 0x08:
            case 0x09:
                output.Append("(Extended group 4) " + Assignment(operation, rx, indirect, store: true, "<INVALID Indirect Rx=Rx op [Ry@] form>"));
                return 2;
            case 0x0a:
            case 0x0b:
                output.Append("(Extended group 5) " + Assignment(operation, rx, "ds:" + indirect, store: true,
                    "<INVALID DS_Indirect Rx=Rx op ds:[Ry@] form>"));
                return 2;
            case 0x18:
            case 0x19:
            case 0x1a:
            case 0x1b:
                output.Append("(Extended group 6) " + Assignment(operation, rx, imm6, store: false, "<INVALID IM6 Rx=Rx op IM6 form>"));
                return 2;
            case 0x0c:
            case 0x0d:
            case 0x0e:
            case 0x0f:
                output.Append("(Extended group 7) " + Assignment(operation, rx, $"[BP+{imm6}]", store: true,
                    "<INVALID Base+Disp6 Rx=Rx op [BP+IM6] form>"));
                return 2;
            case 0x1c:
            case 0x1d:
            case 0x1e:
            case 0x1f:
                output.Append("(Extended group 8) " + Assignment(operation, rx, $"[{imm6}]", store: true, "<INVALID A6 Rx=Rx op [A6] form>"));
                if (operation == Store)
                {
                    output.Writes(ximm & 0x3f);
                }
                else if (valid)
                {
                    output.Reads(ximm & 0x3f);
                }
                return 2;
            default:
                output.Append("<UNKNOWN EXTENDED>");
                return 2;
        }
    }

    /// <summary>Two-operand form "a op= b"; a store writes a into b where the form allows it.</summary>
    private static string Assignment(int operation, string a, string b, bool store, string invalid)
    {
        return operation switch
        {
            0 => $"{a} += {b}",
            1 => $"{a} += {b}, carry",
            2 => $"{a} -= {b}",
            3 => $"{a} -= {b}, carry",
            Compare => $"cmp {a}, {b}",
            Negate => $"{a} = -{b}",
            8 => $"{a} ^= {b}",
            Load => $"{a} = {b}",
            10 => $"{a} |= {b}",
            11 => $"{a} &= {b}",
            Test => $"test {a}, {b}",
            Store when store => $"{b} = {a}",
            _ => invalid
        };
    }

    /// <summary>Three-operand form "destination = left op right"; <paramref name="store"/> is the store's text, or null where invalid.</summary>
    private static string Expression(int operation, string destination, string left, string right, string? store, string invalid)
    {
        return operation switch
        {
            0 => $"{destination} = {left} + {right}",
            1 => $"{destination} = {left} + {right}, carry",
            2 => $"{destination} = {left} - {right}",
            3 => $"{destination} = {left} - {right}, carry",
            Compare => $"cmp {left}, {right}",
            Negate => $"{destination} = -{right}",
            8 => $"{destination} = {left} ^ {right}",
            Load => $"{destination} = {right}",
            10 => $"{destination} = {left} | {right}",
            11 => $"{destination} = {left} & {right}",
            Test => $"test {left}, {right}",
            Store when store is not null => store,
            _ => invalid
        };
    }

    /// <summary>
    /// Pushes R8–R15 downward from Rx, or pops them upward from Rx + 1, over a
    /// count of 1–8 (0 meaning 8) from bits 14..12, at the stack in Rb.
    /// </summary>
    private static string ExtendedPushPop(int ximm)
    {
        int count = (ximm >> 12) & 7;
        if (count == 0)
        {
            count = 8;
        }
        int rx = (ximm >> 9) & 7;
        string stack = AnyRegister(ximm & 0xf);
        if ((ximm & 0x8000) != 0)
        {
            int end = (rx - (count - 1)) & 7;
            return $"(Extended group) push {ExtendedRegisters[rx]}, {ExtendedRegisters[end]} to [{stack}]";
        }
        int start = (rx + 1) & 7;
        return $"(Extended group) pop {ExtendedRegisters[start]}, {ExtendedRegisters[(start + count - 1) & 7]} from [{stack}]";
    }
}
