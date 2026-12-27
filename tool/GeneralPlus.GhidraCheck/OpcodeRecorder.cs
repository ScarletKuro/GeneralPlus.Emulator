// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Text.RegularExpressions;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Diagnostics.Disassembly;

namespace GeneralPlus.GhidraCheck;

/// <summary>Runs opcodes one at a time and writes the state after each.</summary>
internal static partial class OpcodeRecorder
{
    private const uint AddressSpace = 0x400000;
    private const uint FirstAddress = 0x9000;

    // Ghidra keeps decoded instructions by address, so each opcode gets its own for a while.
    private const int Addresses = 2000;
    private const int Spacing = 4;

    private const ushort ExtendedPrefix = 0xff80;

    public static void WriteMemory(string path)
    {
        using var writer = new BinaryWriter(File.Create(path));
        for (uint address = 0; address < AddressSpace; address++)
        {
            writer.Write(PatternMemory.Pattern(address));
        }
    }

    /// <summary>
    /// Writes one line for each valid opcode: address, words, registers and FR before, registers
    /// and FR after, writes, expectation and listing.
    /// </summary>
    public static int WriteOpcodes(string path, CpuSetup setup, bool extended, int part, int parts)
    {
        using var output = new StreamWriter(path);
        int count = 0;
        for (int opcode = part; opcode <= ushort.MaxValue; opcode += parts)
        {
            if (!extended && opcode == ExtendedPrefix)
            {
                continue;
            }

            uint start = FirstAddress + (uint)(count % Addresses * Spacing);
            ushort[] words = extended ? [ExtendedPrefix, (ushort)opcode, 0x0234] : [(ushort)opcode, 0x0234, 0x0567];
            if (Record(start, words, setup) is string line)
            {
                output.WriteLine(line);
                count++;
            }
        }

        return count;
    }

    /// <summary>
    /// Writes the same for instructions whose own address matters, placed where it wraps: at the
    /// first address, at the ends of segments and at the end of memory.
    /// </summary>
    public static int WriteEdges(string path, CpuSetup setup, int part, int parts)
    {
        uint[] starts =
        [
            0, 1, AddressSpace - 2,
            .. Enumerable.Range(1, 62).SelectMany(segment => new[] { ((uint)segment << 16) - 2, ((uint)segment << 16) - 1, (uint)segment << 16 })
        ];
        using var output = new StreamWriter(path);
        int count = 0;
        for (int opcode = part; opcode <= ushort.MaxValue; opcode += parts)
        {
            foreach (ushort[] words in new ushort[][] { [(ushort)opcode, 0x0234, 0x0567], [ExtendedPrefix, (ushort)opcode, 0x0234] })
            {
                DisassembledInstruction instruction = UnspDisassembler.Decode(FirstAddress, address => words[address - FirstAddress]);
                if (opcode == ExtendedPrefix || !UsesOwnAddress().IsMatch(instruction.Text))
                {
                    continue;
                }

                // Jumps run at the start, at the end and at one of the other addresses, which take turns.
                uint turn = starts[count % starts.Length];
                IEnumerable<uint> places = instruction.Text.StartsWith('j') ? starts.Take(3).Append(turn).Distinct() : [turn];
                foreach (uint start in places.Where(start => start + instruction.Words.Length <= AddressSpace - 1))
                {
                    if (Record(start, words, setup) is string line)
                    {
                        output.WriteLine(line);
                        count++;
                    }
                }
            }
        }

        return count;
    }

    private static string? Record(uint start, ushort[] words, CpuSetup setup)
    {
        var memory = new PatternMemory(start, words);
        string text = UnspDisassembler.Decode(start, memory.Read).Text;
        if (text == "--" || text.Contains('<', StringComparison.Ordinal))
        {
            return null;
        }

        var cpu = new UnspCpu(memory, Gpl951xx.MemoryLayout);
        cpu.Reset();
        cpu.Flags = setup.InnerFlags;
        for (int index = 0; index < setup.Registers.Length; index++)
        {
            if (index != 7)
            {
                cpu.State.Registers[index] = setup.Registers[index];
            }
        }

        // After SR, which holds its upper bits.
        cpu.SetProgramCounter(start);
        memory.Writes.Clear();
        try
        {
            cpu.Step();
        }
        catch (NotSupportedException)
        {
            return null;
        }

        IEnumerable<string> after = Enumerable.Range(0, setup.Registers.Length)
            .Select(index => Hex(index == 7 ? cpu.ProgramCounter : cpu.State.Registers[index]));
        return string.Join(' ',
            Hex(start),
            string.Join(',', words.Select(word => Hex(word))),
            string.Join(',', setup.Registers.Append(setup.InnerFlags).Select(value => Hex(value))),
            string.Join(',', after.Append(Hex(cpu.Flags))),
            memory.Writes.Count == 0 ? "-" : string.Join(',', memory.Writes.Select(write => $"{Hex(write.Address)}={Hex(write.Value)}")),
            Expect(words, text),
            text);
    }

    private static string Hex(uint value)
    {
        return value.ToString("x", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// What the module promises for an instruction: <c>exact</c>; <c>segment</c>, exact but for a
    /// change of the code segment through SR, which it does not follow; <c>named</c>, shown as a
    /// named operation without its result; or <c>optional</c>, exact if it decodes at all. The last
    /// can also follow <c>segment</c>.
    /// </summary>
    private static string Expect(ushort[] words, string text)
    {
        if (text.StartsWith("div", StringComparison.Ordinal))
        {
            return "named";
        }

        if (WritesSr().IsMatch(text))
        {
            // Only the ordinary forms with other registers as operands have to decode.
            bool ordinary = words[0] != ExtendedPrefix && UsesSrOrPc().Count(text) == 1 && text != "sr = ds" && text != "sr = fr";
            return ordinary ? "segment" : "segment-optional";
        }

        return IsUnusual(words, text) ? "optional" : "exact";
    }

    private static bool IsUnusual(ushort[] words, string text)
    {
        if (UsesSrOrPc().IsMatch(text))
        {
            return true;
        }

        if (words[0] == ExtendedPrefix)
        {
            // SR or PC as Ra is encoded but not shown by comparisons; a register store has no documented form.
            bool srOrPc = (words[1] & 0x0100) == 0 && ((words[1] >> 9) & 7) >= 6;
            bool registerStore = (words[1] >> 12) == 13 && ((words[1] >> 4) & 0xf) == 0;
            return srOrPc || registerStore;
        }

        int group = words[0] >> 12;
        bool pcDestination = ((words[0] >> 9) & 7) == 7 && ((words[0] >> 6) & 7) == 4 && group < 14;
        // The CPU also multiplies for encodings around the documented one.
        bool loneMultiply = group >= 14 && (words[0] & 0xc0) == 0 && text.StartsWith("MR", StringComparison.Ordinal) && (words[0] & 0x38) != 8;
        return pcDestination || loneMultiply;
    }

    [GeneratedRegex(@"^(\(.*\) )?((sr|(setb|clrb|invb) sr)\b|pop .*\bsr from)")]
    private static partial Regex WritesSr();

    [GeneratedRegex(@"^(j|call|goto|ret)|\b(sr|pc)\b")]
    private static partial Regex UsesOwnAddress();

    [GeneratedRegex(@"\b(sr|pc)\b")]
    private static partial Regex UsesSrOrPc();
}
