// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Diagnostics.Disassembly;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

/// <summary>
/// The listing against the CPU: every opcode is executed, and must take as many
/// words, change the registers and write the memory its text says, and go where its flow says.
/// </summary>
public sealed class ListingExecutionTests
{
    private const uint Start = 0x9000;
    private const uint AllFlags = UnspCpu.Negative | UnspCpu.Zero | UnspCpu.Sign | UnspCpu.Carry;

    // Distinct values, with pointers in RAM, a negative number and a data segment.
    private static readonly uint[] Registers =
        [0x2700, 0x0009, 0x0103, 0x8421, 0x0305, 0x0407, 0x0840, 0, 0x0509, 0x060b, 0x9d0d, 0x070f, 0x0811, 0x0913, 0x0a15, 0x0b17];

    [Fact]
    public void EveryBaseInstructionDoesWhatItsListingSays()
    {
        int compared = 0;
        var differences = new StringBuilder();
        for (int opcode = 1; opcode < 0xffff; opcode++)
        {
            if (opcode != 0xff80)
            {
                compared += Compare([(ushort)opcode, 0x0234, 0x0567], differences);
            }
        }
        Assert.True(differences.Length == 0, differences.ToString());
        Assert.True(compared > 45000, $"only {compared} compared");
    }

    [Fact]
    public void EveryExtendedInstructionDoesWhatItsListingSays()
    {
        int compared = 0;
        var differences = new StringBuilder();
        for (int second = 0; second <= 0xffff; second++)
        {
            compared += Compare([0xff80, (ushort)second, 0x0234], differences);
        }
        Assert.True(differences.Length == 0, differences.ToString());
        Assert.True(compared > 38000, $"only {compared} compared");
    }

    /// <summary>Returns whether the instruction's effects were compared, not only its length.</summary>
    private static int Compare(ushort[] words, StringBuilder differences)
    {
        ushort Memory(uint address) => address - Start < (uint)words.Length ? words[address - Start] : (ushort)((address * 0x9e37) ^ (address >> 5));
        DisassembledInstruction listed = UnspDisassembler.Decode(Start, Memory);
        var bus = new RecordingBus(Memory);
        var cpu = new UnspCpu(bus, Gpl951xx.MemoryLayout);
        cpu.Reset();
        cpu.SetProgramCounter(Start);
        for (int register = 0; register < Registers.Length; register++)
        {
            if (register != 7)
            {
                cpu.State.Registers[register] = Registers[register];
            }
        }
        bus.Reset();
        try
        {
            cpu.Step();
        }
        catch (NotSupportedException)
        {
            // The CPU does not implement the encoding: there is nothing to compare.
            return 0;
        }

        var problems = new List<string>();
        int length = bus.Fetched(Start);
        // Reading data at PC is not told from fetching the next word.
        bool readsAtProgramCounter = words[0] != 0xff80
            && ((words[0] & 0x01c7) == 0x00c7 || listed.Text.Contains("[pc]", StringComparison.Ordinal));
        if (length != listed.Words.Length && !readsAtProgramCounter)
        {
            problems.Add($"takes {length} words, listed as {listed.Words.Length}");
        }
        // Not told by the flow: a write to SR changes the segment, and PC as a pointer moves.
        bool leaves = (ushort)cpu.ProgramCounter != (ushort)(Start + listed.Words.Length);
        bool movesPointer = listed.Text.Contains("[pc", StringComparison.Ordinal) || listed.Text.Contains("[++pc", StringComparison.Ordinal);
        // A branch may not be taken or lead to the next word, and PC may be set to what it is.
        bool mayStay = listed.Flow is InstructionFlow.Branch or InstructionFlow.NearJump || listed.Text.Contains("pc", StringComparison.Ordinal);
        bool valid = !listed.Text.Contains('<', StringComparison.Ordinal);
        if (valid && (leaves ? listed.Flow == InstructionFlow.Next && !movesPointer : listed.Flow != InstructionFlow.Next && !mayStay))
        {
            problems.Add($"goes to {cpu.ProgramCounter:x6}, listed as {listed.Flow}");
        }
        uint[] before = [.. Registers];
        before[7] = (ushort)(Start + listed.Words.Length);
        // Whether PC as an operand counts the instruction's second word is not
        // documented; the CPU follows the MAME reference, and the text cannot say.
        string source = listed.Text.StartsWith("pc = ", StringComparison.Ordinal) ? listed.Text[5..] : listed.Text;
        bool undocumented = words[0] != 0xff80 && listed.Words.Length == 2 && source.Contains("pc", StringComparison.Ordinal);
        ListedInstruction? expected = undocumented ? null : ListedInstruction.Run(listed.Text, before, Memory);
        if (expected is not null)
        {
            // Two things the text does not tell: a plain "[address] = register" is
            // a store or a load, and a compare or memory result whose unused
            // destination field names PC leaves the flags alone.
            bool namesProgramCounter = words[0] == 0xff80 ? (words[1] & 0x0f00) == 0x0e00 : (words[0] & 0x0e00) == 0x0e00;
            bool compares = listed.Text.Contains("cmp ", StringComparison.Ordinal) || listed.Text.Contains("test ", StringComparison.Ordinal);
            bool memoryResult = listed.Text.Contains("] = ", StringComparison.Ordinal);
            bool plain = memoryResult && !listed.Text[listed.Text.IndexOf("] = ", StringComparison.Ordinal)..].AsSpan(4).ContainsAny("+-^|&");
            bool hidesFlags = plain || ((compares || memoryResult) && namesProgramCounter);
            for (int register = 0; register < expected.Registers.Length; register++)
            {
                uint mask = register == 6 && hidesFlags ? ~AllFlags : uint.MaxValue;
                if (((cpu.State.Registers[register] ^ expected.Registers[register]) & mask) != 0)
                {
                    problems.Add($"register {register} is {cpu.State.Registers[register]:x4}, listed {expected.Registers[register]:x4}");
                }
            }
            if (!bus.Writes.SequenceEqual(expected.Writes))
            {
                problems.Add($"writes {Describe(bus.Writes)}, listed {Describe(expected.Writes)}");
            }
        }
        if (problems.Count > 0 && differences.Length < 8000)
        {
            differences.Append(string.Join(' ', listed.Words.Select(word => word.ToString("x4")))).Append(" | ").Append(listed.Text)
                .Append(" | ").AppendJoin("; ", problems).Append('\n');
        }
        return expected is null ? 0 : 1;
    }

    private static string Describe(IEnumerable<(uint Address, ushort Value)> writes)
    {
        return string.Join(' ', writes.Select(write => $"[{write.Address:x6}]={write.Value:x4}"));
    }

    private sealed class RecordingBus(Func<uint, ushort> memory) : CpuBus
    {
        private readonly HashSet<uint> _reads = [];

        public List<(uint Address, ushort Value)> Writes { get; } = [];

        public void Reset()
        {
            _reads.Clear();
            Writes.Clear();
        }

        /// <summary>How many consecutive words were read from an address on.</summary>
        public int Fetched(uint start)
        {
            int count = 0;
            while (_reads.Contains(start + (uint)count))
            {
                count++;
            }
            return count;
        }

        public override ushort Read(uint address)
        {
            _reads.Add(address);
            return memory(address);
        }

        public override void Write(uint address, ushort value)
        {
            Writes.Add((address, value));
        }
    }
}
