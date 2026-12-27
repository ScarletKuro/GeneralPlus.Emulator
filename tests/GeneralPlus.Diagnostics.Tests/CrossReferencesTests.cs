// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Diagnostics.Disassembly;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class CrossReferencesTests
{
    private const ushort Return = 0x9a90;

    private readonly ushort[] _memory = new ushort[0x400000];

    [Theory]
    [InlineData(CrossReferenceKind.Read, 0x9311, 0x1901)] // r1 = [1901]
    [InlineData(CrossReferenceKind.Read, 0x4311, 0x1901)] // cmp r1, [1901]
    [InlineData(CrossReferenceKind.Write, 0xd319, 0x1901)] // [1901] = r1
    [InlineData(CrossReferenceKind.Write, 0x031a, 0x1901)] // [1901] = r1 + r2
    [InlineData(CrossReferenceKind.Read, 0xf243, 0x1901)] // tstb [1901],3
    [InlineData(CrossReferenceKind.Modify, 0xf253, 0x1901)] // setb [1901],3
    [InlineData(CrossReferenceKind.Number, 0x9309, 0x1901)] // r1 = 1901
    [InlineData(CrossReferenceKind.Read, 0xff80, 0x9168, 0x1901)] // r8 = [1901]
    [InlineData(CrossReferenceKind.Write, 0xff80, 0xd178, 0x1901)] // [1901] = r8
    [InlineData(CrossReferenceKind.Number, 0xff80, 0x9148, 0x1901)] // r8 = 1901
    [InlineData(CrossReferenceKind.Call, 0xf040, 0x1901)] // call 001901
    [InlineData(CrossReferenceKind.Jump, 0xfe80, 0x1901)] // goto 001901
    public void EveryWayToNameAnAddressIsFound(CrossReferenceKind kind, int first, int second, int third = Return)
    {
        Place(0x9000, (ushort)first, (ushort)second, (ushort)third, Return);

        CrossReference found = Assert.Single(CrossReferences.Find(0x1901, address => _memory[address]).Found);

        Assert.Equal(kind, found.Kind);
        Assert.Equal(0x9000u, found.Instruction.Address);
    }

    [Fact]
    public void AConditionalJumpIsFoundFromBothSides()
    {
        Place(0x9000, 0x5e02, 0xf165, 0xf165, Return); // je 9003
        Place(0x9010, 0x4e4e, Return); // jne 9003

        CrossReferences references = CrossReferences.Find(0x9003, address => _memory[address]);

        Assert.Equal([0x9000u, 0x9010u], references.Found.Select(reference => reference.Instruction.Address));
        Assert.All(references.Found, reference => Assert.Equal(CrossReferenceKind.Jump, reference.Kind));
    }

    /// <summary>The same words followed by no valid code are counted, not listed.</summary>
    [Fact]
    public void MatchesInDataAreCountedApart()
    {
        Place(0x9000, 0x9311, 0x1901);

        CrossReferences references = CrossReferences.Find(0x1901, address => _memory[address]);

        Assert.Empty(references.Found);
        Assert.Equal(1, references.Unlikely);
    }

    /// <summary>A comparison takes the word as an address without using it, and DS makes another address of it.</summary>
    [Theory]
    [InlineData(0x431a)]
    [InlineData(0xf653)]
    public void FormsThatDoNotUseTheAddressAreNotReferences(int first)
    {
        Place(0x9000, (ushort)first, 0x1901, Return);

        CrossReferences references = CrossReferences.Find(0x1901, address => _memory[address]);

        Assert.Empty(references.Found);
        Assert.Equal(0, references.Unlikely);
    }

    private void Place(int address, params ushort[] words)
    {
        words.CopyTo(_memory, address);
    }
}
