// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text.RegularExpressions;

namespace GeneralPlus.Diagnostics.Tests;

/// <summary>
/// Carries out an instruction from its listing alone, knowing nothing of its
/// encoding or of the CPU core: what a reader of the text expects to happen.
/// </summary>
internal sealed partial class ListedInstruction
{
    private const int Status = 6;
    private const int ProgramCounter = 7;
    private const uint Negative = 0x200;
    private const uint Zero = 0x100;
    private const uint Sign = 0x80;
    private const uint Carry = 0x40;
    private const uint ArithmeticFlags = Negative | Zero | Sign | Carry;
    private const uint LogicFlags = Negative | Zero;

    private static readonly string[] Names =
        ["sp", "r1", "r2", "r3", "r4", "bp", "sr", "pc", "r8", "r9", "r10", "r11", "r12", "r13", "r14", "r15"];

    private readonly Func<uint, ushort> _memory;

    private ListedInstruction(uint[] registers, Func<uint, ushort> memory)
    {
        Registers = registers;
        _memory = memory;
    }

    /// <summary>The registers after the instruction.</summary>
    public uint[] Registers { get; }

    /// <summary>The words written, in order.</summary>
    public List<(uint Address, ushort Value)> Writes { get; } = [];

    /// <summary>Carries out the text, or returns null when it is not a data instruction this reader knows.</summary>
    /// <param name="text">The listing.</param>
    /// <param name="registers">The registers before it, with PC past the instruction.</param>
    /// <param name="memory">What memory holds.</param>
    public static ListedInstruction? Run(string text, uint[] registers, Func<uint, ushort> memory)
    {
        text = GroupPrefix().Replace(text, "").Replace("BP", "bp", StringComparison.Ordinal);
        var run = new ListedInstruction([.. registers], memory);
        return run.Jump(text) || run.FarTransfer(text) || run.Segment(text) || run.Transfer(text) || run.Bit(text) || run.Multiply(text) || run.Compute(text) ? run : null;
    }

    private bool Jump(string text)
    {
        Match match = JumpTo().Match(text);
        if (!match.Success)
        {
            return false;
        }
        uint status = Registers[Status];
        bool negative = (status & Negative) != 0;
        bool zero = (status & Zero) != 0;
        bool sign = (status & Sign) != 0;
        bool carry = (status & Carry) != 0;
        bool taken = match.Groups[1].Value switch
        {
            "jb" => !carry,
            "jae" => carry,
            "jge" => !sign,
            "jl" => sign,
            "jne" => !zero,
            "je" => zero,
            "jpl" => !negative,
            "jmi" => negative,
            "jbe" => zero || !carry,
            "ja" => !zero && carry,
            "jle" => zero || sign,
            "jg" => !zero && !sign,
            "jvc" => negative == sign,
            "jvs" => negative != sign,
            _ => true
        };
        if (taken)
        {
            uint target = uint.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            Registers[ProgramCounter] = target & 0xffff;
        }
        return true;
    }

    private bool FarTransfer(string text)
    {
        Match match = FarTarget().Match(text);
        if (!match.Success)
        {
            return false;
        }
        if (match.Groups[1].Value == "call")
        {
            Write(Registers[0], (ushort)Registers[ProgramCounter]);
            Write(Registers[0] - 1, (ushort)Registers[Status]);
            Registers[0] -= 2;
        }
        uint target = uint.Parse(match.Groups[2].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        Registers[ProgramCounter] = target & 0xffff;
        Registers[Status] = (Registers[Status] & ~0x3fu) | (target >> 16);
        return true;
    }

    private bool Segment(string text)
    {
        if (text.StartsWith("ds = ", StringComparison.Ordinal))
        {
            Registers[Status] = (Registers[Status] & 0x3ff) | ((uint)(Value(text[5..]) & 0x3f) << 10);
            return true;
        }
        if (text.EndsWith(" = ds", StringComparison.Ordinal))
        {
            Store(text[..^5], (ushort)(Registers[Status] >> 10));
            return true;
        }
        return false;
    }

    private bool Compute(string text)
    {
        Match negation = Negation().Match(text);
        if (negation.Success)
        {
            string negated = negation.Groups[1].Value;
            Store(negated, Calculate("neg", 0, Value(negation.Groups[2].Value), false, SetsFlags(negated)));
            return true;
        }

        bool withCarry = text.EndsWith(", carry", StringComparison.Ordinal);
        string body = withCarry ? text[..^7] : text;
        Match match = Comparison().Match(body);
        if (match.Success)
        {
            ushort first = Value(match.Groups[2].Value);
            ushort second = Value(match.Groups[3].Value);
            Calculate(match.Groups[1].Value == "cmp" ? "-" : "&", first, second, false, true);
            return true;
        }
        match = Update().Match(body);
        if (match.Success)
        {
            string target = match.Groups[1].Value;
            ushort first = Value(target);
            Store(target, Calculate(match.Groups[2].Value, first, Value(match.Groups[3].Value), withCarry, SetsFlags(target)));
            return true;
        }
        match = Assignment().Match(body);
        if (!match.Success || (!Memory().IsMatch(match.Groups[1].Value) && Array.IndexOf(Names, match.Groups[1].Value) < 0))
        {
            return false;
        }
        string destination = match.Groups[1].Value;
        string expression = match.Groups[2].Value;
        bool fromMemory = destination.Contains('[', StringComparison.Ordinal);
        if (match.Groups[3].Success)
        {
            string flagRegister = fromMemory ? match.Groups[4].Value : destination;
            ushort result = Calculate(match.Groups[5].Value, Value(match.Groups[4].Value), Value(match.Groups[6].Value), withCarry, SetsFlags(flagRegister));
            Store(destination, result);
            return true;
        }
        if (!IsOperand(expression.TrimStart('-')))
        {
            return false;
        }
        if (expression.StartsWith('-'))
        {
            Store(destination, Calculate("neg", 0, Value(expression[1..]), false, SetsFlags(destination)));
        }
        else if (fromMemory)
        {
            // A store sets no flags. The rare load whose destination is memory
            // reads alike, so callers cannot tell its flags from the text.
            Store(destination, Value(expression));
        }
        else
        {
            // Shifts by a register are not ALU operations and leave the flags alone.
            Match shift = Shift().Match(expression);
            bool byRegister = shift.Success && Array.IndexOf(Names, shift.Groups[3].Value) >= 0;
            Store(destination, Calculate("=", 0, Value(expression), false, !byRegister && SetsFlags(destination)));
        }
        return true;
    }

    private bool Transfer(string text)
    {
        Match match = Stack().Match(text);
        if (!match.Success)
        {
            return false;
        }
        int first = Array.IndexOf(Names, match.Groups[2].Value);
        int last = Array.IndexOf(Names, match.Groups[3].Value);
        int pointer = Array.IndexOf(Names, match.Groups[4].Value);
        int bank = first & 8;
        int count = ((last - first) & 7) + 1;
        if (match.Groups[1].Value == "pop")
        {
            for (int index = 0; index < count; index++)
            {
                Registers[pointer] = (ushort)(Registers[pointer] + 1);
                ushort value = _memory(Registers[pointer]);
                Registers[bank | ((first + index) & 7)] = value;
            }
            return true;
        }
        // Base pushes list their lowest register first, extended ones their highest.
        int highest = bank == 0 ? last : first;
        count = bank == 0 ? count : ((first - last) & 7) + 1;
        for (int index = 0; index < count; index++)
        {
            Write(Registers[pointer], (ushort)Registers[bank | ((highest - index) & 7)]);
            Registers[pointer] = (ushort)(Registers[pointer] - 1);
        }
        return true;
    }

    private bool Bit(string text)
    {
        Match match = BitOperation().Match(text);
        if (!match.Success)
        {
            return false;
        }
        string operand = match.Groups[3].Value;
        int bit = (operand.All(char.IsAsciiDigit) ? int.Parse(operand, CultureInfo.InvariantCulture) : Value(operand)) & 15;
        string target = match.Groups[2].Value;
        bool inMemory = target.Contains('[', StringComparison.Ordinal);
        uint address = inMemory ? Address(target) : 0;
        ushort value = inMemory ? _memory(address) : Value(target);
        Registers[Status] = (Registers[Status] & ~Zero) | ((value >> bit & 1) == 0 ? Zero : 0);
        if (match.Groups[1].Value == "tstb")
        {
            return true;
        }
        var result = (ushort)(match.Groups[1].Value switch
        {
            "setb" => value | (1 << bit),
            "clrb" => value & ~(1 << bit),
            _ => value ^ (1 << bit)
        });
        if (inMemory)
        {
            Write(address, result);
        }
        else
        {
            Store(target, result);
        }
        return true;
    }

    private bool Multiply(string text)
    {
        Match match = Multiplication().Match(text);
        if (!match.Success)
        {
            return false;
        }
        string mode = match.Groups[3].Value;
        ushort first = Value(match.Groups[1].Value);
        ushort second = Value(match.Groups[2].Value);
        long product = (mode[0] == 's' ? (short)first : first) * (long)(mode[1] == 's' ? (short)second : second);
        Registers[3] = (ushort)product;
        Registers[4] = (ushort)(product >> 16);
        return true;
    }

    private ushort Calculate(string operation, ushort first, ushort second, bool withCarry, bool setsFlags)
    {
        uint carry = (Registers[Status] & Carry) != 0 ? 1u : 0;
        bool arithmetic = operation is "+" or "-";
        ushort addend = operation == "-" ? (ushort)~second : second;
        uint sum = (uint)first + addend + (withCarry ? carry : operation == "-" ? 1u : 0);
        var result = (ushort)(operation switch
        {
            "+" or "-" => (int)sum,
            "neg" => 0 - second,
            "^" => first ^ second,
            "|" => first | second,
            "&" => first & second,
            _ => second
        });
        if (setsFlags)
        {
            uint flags = (result & 0x8000) != 0 ? Negative : 0;
            flags |= result == 0 ? Zero : 0;
            if (arithmetic)
            {
                bool carried = sum > 0xffff;
                flags |= carried ? Carry : 0;
                int signed = (short)first + (short)addend + (int)(sum - first - addend);
                // S is the sign of the exact signed result.
                flags |= signed < 0 ? Sign : 0;
            }
            Registers[Status] = (Registers[Status] & ~(arithmetic ? ArithmeticFlags : LogicFlags)) | flags;
        }
        return result;
    }

    private ushort Value(string operand)
    {
        Match shifted = Shift().Match(operand);
        if (shifted.Success)
        {
            ushort value = Value(shifted.Groups[1].Value);
            string amount = shifted.Groups[3].Value;
            int count = Array.IndexOf(Names, amount) >= 0 ? Value(amount) & 31 : int.Parse(amount, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            // Rotates bring in the shift buffer, which starts empty.
            return (ushort)(shifted.Groups[2].Value switch
            {
                "asr" => (short)value >> count,
                "lsr" or "ror" => value >> count,
                _ => value << count
            });
        }
        int register = Array.IndexOf(Names, operand);
        if (register >= 0)
        {
            return (ushort)Registers[register];
        }
        return operand.Contains('[', StringComparison.Ordinal)
            ? _memory(Address(operand))
            : ushort.Parse(operand, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    /// <summary>The address of a memory operand, moving its pointer as the text says.</summary>
    private uint Address(string operand)
    {
        Match match = Memory().Match(operand);
        string name = match.Groups[3].Value;
        int register = Array.IndexOf(Names, name);
        uint segment = match.Groups[1].Success ? (Registers[Status] >> 10) << 16 : 0;
        if (register < 0)
        {
            return segment | uint.Parse(name, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }
        if (match.Groups[4].Value.StartsWith('+') && match.Groups[4].Length > 2)
        {
            return (ushort)(Registers[register] + uint.Parse(match.Groups[4].Value.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture));
        }
        if (match.Groups[2].Success)
        {
            Registers[register] = (ushort)(Registers[register] + 1);
        }
        uint address = segment | Registers[register];
        if (match.Groups[4].Success)
        {
            Registers[register] = (ushort)(Registers[register] + (match.Groups[4].Value == "++" ? 1 : -1));
        }
        return address;
    }

    private void Store(string destination, ushort value)
    {
        int register = Array.IndexOf(Names, destination);
        if (register >= 0)
        {
            Registers[register] = value;
            return;
        }
        Write(Address(destination), value);
    }

    private void Write(uint address, ushort value)
    {
        Writes.Add((address, value));
    }

    private static bool SetsFlags(string destination)
    {
        return Array.IndexOf(Names, destination) != ProgramCounter;
    }

    private static bool IsOperand(string text)
    {
        return Shift().IsMatch(text) || Memory().IsMatch(text) || Array.IndexOf(Names, text) >= 0
            || ushort.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out _);
    }

    [GeneratedRegex(@"^\(Extended group[^)]*\) ")]
    private static partial Regex GroupPrefix();

    [GeneratedRegex(@"^(j[a-z]+) ([0-9a-f]+)$")]
    private static partial Regex JumpTo();

    [GeneratedRegex(@"^(call|goto) ([0-9a-f]{6})$")]
    private static partial Regex FarTarget();

    [GeneratedRegex(@"^(\S+) =- (.+)$")]
    private static partial Regex Negation();

    [GeneratedRegex(@"^(cmp|test) (.+), (.+)$")]
    private static partial Regex Comparison();

    [GeneratedRegex(@"^(\S+) ([-+^|&])= (.+)$")]
    private static partial Regex Update();

    [GeneratedRegex(@"^(\S+) = (((\S+) ([-+^|&]) (\S+))|.+)$")]
    private static partial Regex Assignment();

    [GeneratedRegex(@"^(push|pop) (\w+), (\w+) (?:to|from) \[(\w+)\]$")]
    private static partial Regex Stack();

    [GeneratedRegex(@"^(tstb|setb|clrb|invb) (\S+),(\w+)$")]
    private static partial Regex BitOperation();

    [GeneratedRegex(@"^MR = (\w+)\*(\w+), (uu|us|ss)$")]
    private static partial Regex Multiplication();

    [GeneratedRegex(@"^(\w+) (asr|lsl|lsr|rol|ror) (\w+)$")]
    private static partial Regex Shift();

    [GeneratedRegex(@"^(ds:)?\[(\+\+)?(\w+?)(\+\+|--|\+[0-9a-f]+)?\]$")]
    private static partial Regex Memory();
}
