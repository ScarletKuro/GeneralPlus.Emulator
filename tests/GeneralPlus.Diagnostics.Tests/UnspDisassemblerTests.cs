// SPDX-License-Identifier: GPL-2.0-or-later
using System.Security.Cryptography;
using System.Text;
using GeneralPlus.Diagnostics.Disassembly;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class UnspDisassemblerTests
{
    /// <summary>
    /// SHA-256 of <see cref="Listing"/>: the disassembly of every opcode with
    /// each extension pair at each address, and of every extended instruction.
    /// Pins the text; <see cref="ListingExecutionTests"/> checks its meaning. Change this only for a
    /// deliberate output change.
    /// </summary>
    private const string ListingHash = "F5BE09B122A47F971348F37F1DD562E6D693FF429C22B4D785C47972297F92EF";

    // Extension words following the opcode: zero, ordinary, all ones and sign/bit-field edges.
    private static readonly (ushort First, ushort Second)[] Extensions =
        [(0x0000, 0x0000), (0x1234, 0x5678), (0xffff, 0x8001), (0x00c0, 0x003f)];

    // An ordinary address, and the top of the address space where operands wrap.
    private static readonly uint[] Addresses = [0x9000, 0x3ffffe];

    [Theory]
    [InlineData(0xffff, "--", 1)]
    [InlineData(0x9241, "r1 = 01", 1)]
    [InlineData(0xf165, "nop", 1)]
    [InlineData(0x9a98, "reti", 1)]
    public void DecodesKnownInstructions(int opcode, string text, int length)
    {
        DisassembledInstruction decoded = UnspDisassembler.Decode(0x9000, address => address == 0x9000 ? (ushort)opcode : (ushort)0);
        Assert.Equal(text, decoded.Text);
        Assert.Equal(length, decoded.Words.Length);
    }

    /// <summary>Jumps, calls and far jumps report where they go, wrapped as the CPU wraps; register-indirect transfers cannot.</summary>
    [Theory]
    [InlineData(0x9000u, 0x4e09, 0x0000, 0x900au)] // jne forward
    [InlineData(0x9000u, 0xee44, 0x0000, 0x8ffdu)] // jmp backward
    [InlineData(0x0000u, 0xee7f, 0x0000, 0x3fffc2u)] // jmp backward past address 0
    [InlineData(0x9000u, 0xf041, 0x2345, 0x012345u)] // call
    [InlineData(0x9000u, 0xfe81, 0x2345, 0x012345u)] // goto
    public void TransfersReportTheirTarget(uint address, int opcode, int extension, uint target)
    {
        DisassembledInstruction decoded = UnspDisassembler.Decode(address, word => word == address ? (ushort)opcode : (ushort)extension);
        Assert.Equal(target, decoded.Target);
    }

    [Theory]
    [InlineData(0xf161)] // call mr
    [InlineData(0xfec0)] // goto mr
    [InlineData(0x9241)] // r1 = 01
    public void OtherInstructionsHaveNoTarget(int opcode)
    {
        Assert.Null(UnspDisassembler.Decode(0x9000, word => word == 0x9000 ? (ushort)opcode : (ushort)0).Target);
    }

    [Fact]
    public void BackwardBranchFormattingPreservesUnsignedReferenceAddress()
    {
        Assert.Equal("jmp ffffffc2", UnspDisassembler.Decode(0, _ => 0xee7f).Text);
    }

    /// <summary>
    /// Every opcode decodes to the same text and length as before. On a
    /// mismatch the listing is written to the temporary directory for diffing.
    /// </summary>
    [Fact]
    public void EveryOpcodeDecodesAsBefore()
    {
        string listing = Listing();
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(listing)));
        if (hash != ListingHash)
        {
            string path = Path.Combine(Path.GetTempPath(), $"unsp-disassembly-{hash[..12]}.txt");
            File.WriteAllText(path, listing);
            Assert.Fail($"Disassembly listing hash {hash} differs from {ListingHash}; listing written to {path}.");
        }
    }

    private static string Listing()
    {
        var text = new StringBuilder();
        foreach (uint address in Addresses)
        {
            foreach ((ushort first, ushort second) in Extensions)
            {
                for (int opcode = 0; opcode <= ushort.MaxValue; opcode++)
                {
                    ushort Peek(uint word) => word == address ? (ushort)opcode
                        : word == ((address + 1) & 0x3fffff) ? first
                        : second;
                    Append(text, UnspDisassembler.Decode(address, Peek));
                }
            }
        }
        // The extended prefix decodes a whole instruction from its second word.
        foreach (ushort third in new ushort[] { 0x1234, 0xfedc })
        {
            for (int second = 0; second <= ushort.MaxValue; second++)
            {
                ushort Peek(uint word) => word == 0x9000 ? (ushort)0xff80 : word == 0x9001 ? (ushort)second : third;
                Append(text, UnspDisassembler.Decode(0x9000, Peek));
            }
        }
        return text.ToString();
    }

    private static void Append(StringBuilder text, DisassembledInstruction instruction)
    {
        text.Append(instruction.Address.ToString("x6")).Append(' ')
            .Append(string.Join(' ', instruction.Words.Select(word => word.ToString("x4")))).Append(" | ")
            .Append(instruction.Text).Append('\n');
    }
}
