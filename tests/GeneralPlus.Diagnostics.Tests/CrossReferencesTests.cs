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

    [Theory]
    [InlineData(CrossReferenceKind.Read, 0x95c9)] // r2 = [09]
    [InlineData(CrossReferenceKind.Write, 0xd3c9)] // [09] = r1
    [InlineData(CrossReferenceKind.Read, 0xff80, 0x91c9)] // r8 = [09]
    [InlineData(CrossReferenceKind.Write, 0xff80, 0xd1c9)] // [09] = r8
    public void ASixBitAddressIsFound(CrossReferenceKind kind, int first, int second = Return)
    {
        Place(0x9000, (ushort)first, (ushort)second, Return);

        CrossReference found = Assert.Single(CrossReferences.Find(9, address => _memory[address]).Found);

        Assert.Equal(kind, found.Kind);
        Assert.Equal(0x9000u, found.Instruction.Address);
    }

    /// <summary>The number FF80 before an instruction is not the prefix of an extended one.</summary>
    [Theory]
    [InlineData(0x9309, 0xff80)] // r1 = ff80
    [InlineData(0xff80, 0x9148, 0xff80)] // r8 = ff80
    public void AnInstructionAfterThePrefixAsANumberIsFound(int first, int second, int? third = null)
    {
        ushort[] before = third is { } last ? [(ushort)first, (ushort)second, (ushort)last] : [(ushort)first, (ushort)second];
        Place(0x9000, [.. before, 0xd311, 0x1901, Return]); // [1901] = r1

        CrossReference found = Assert.Single(CrossReferences.Find(0x1901, address => _memory[address]).Found);

        Assert.Equal(CrossReferenceKind.Write, found.Kind);
        Assert.Equal(0x9000u + (uint)before.Length, found.Instruction.Address);
    }

    /// <summary>Data that reads FF80 does not hide an instruction it cannot be the prefix of.</summary>
    [Fact]
    public void AnInstructionAfterSkippedDataIsFound()
    {
        Place(0x9040, 0xee01, 0xff80, 0xd311, 0x1901, Return); // jmp 9042, data, [1901] = r1

        CrossReference found = Assert.Single(CrossReferences.Find(0x1901, address => _memory[address]).Found);

        Assert.Equal(0x9042u, found.Instruction.Address);
    }

    [Theory]
    [InlineData(0x3fffff, 0xee02, 2)] // jmp 000002
    [InlineData(0x000001, 0xee44, 0x3ffffe)] // jmp 3ffffe
    public void AJumpAcrossTheEndOfMemoryIsFound(int from, int jump, uint target)
    {
        Place(from, (ushort)jump);

        CrossReference found = Assert.Single(CrossReferences.Find(target, address => _memory[address]).Found);

        Assert.Equal(CrossReferenceKind.Jump, found.Kind);
        Assert.Equal((uint)from, found.Instruction.Address);
    }

    /// <summary>What follows a jump through a table is the table, not code.</summary>
    [Theory]
    [InlineData(0x9fc4)] // pc = [04]
    [InlineData(0xff80, 0x9e08)] // pc = r8
    public void AReferenceBeforeACalculatedJumpIsFound(int first, int? second = null)
    {
        ushort[] jump = second is { } next ? [(ushort)first, (ushort)next] : [(ushort)first];
        Place(0x9000, [0x9311, 0x1901, .. jump]); // r1 = [1901]

        CrossReferences references = CrossReferences.Find(0x1901, address => _memory[address]);

        Assert.Single(references.Found);
        Assert.Equal(0, references.Unlikely);
    }

    /// <summary>Arithmetic on PC is common in data and does not make code of what is before it.</summary>
    [Fact]
    public void AReferenceBeforeArithmeticOnPcIsUnlikely()
    {
        Place(0x9000, 0x9311, 0x1901, 0x0f04); // r1 = [1901]; pc += r4

        CrossReferences references = CrossReferences.Find(0x1901, address => _memory[address]);

        Assert.Empty(references.Found);
        Assert.Equal(1, references.Unlikely);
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
