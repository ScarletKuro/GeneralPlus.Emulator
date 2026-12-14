// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class RemovableFlashTests
{
    [Theory]
    [InlineData(0x20000)]
    [InlineData(0x400000)]
    public void CheckpointsRecordTheCardButNotItsContents(int size)
    {
        Gpl951xx empty = SyntheticMachine.Create();
        empty.RunFrame();
        Gpl951xx source = Opened(new byte[size]);
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();
        Gpl951xx destination = SyntheticMachine.Create();

        Assert.True(checkpoint.Length - empty.CreateCheckpoint().Length < 100);
        Assert.True(destination.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Null(destination.RemovableFlash);
        Assert.Equal(new string('A', 64), destination.PendingRemovableFlashHash);
        Assert.Equal("card.bin", destination.PendingRemovableFlashName);
        // A checkpoint taken while the card is awaited still records it.
        Assert.Equal(checkpoint, destination.CreateCheckpoint());
    }

    [Fact]
    public void ChipSelectFramesCommandsAndEightByteReceiveFifo()
    {
        Gpl951xx machine = Opened();
        Select(machine, true);
        Assert.Equal(255, Transfer(machine, 0x9f));
        Assert.Equal(0xc2, Transfer(machine, 0));
        Assert.Equal(0x23, Transfer(machine, 0));
        Assert.Equal(0x11, Transfer(machine, 0));
        Select(machine, false);
        Assert.Equal(255, Transfer(machine, 0x9f));
        Select(machine, true);
        Transfer(machine, 3);
        Transfer(machine, 0);
        Transfer(machine, 0);
        Transfer(machine, 0);
        for (int i = 0; i < 8; i++)
        {
            machine.Bus.Write(0x7942, 0);
        }
        Assert.Equal(8, machine.Bus.Read(0x7945) & 8);
        Assert.Equal(7, machine.Bus.Read(0x7943));
        for (int i = 0; i < 8; i++)
        {
            Assert.Equal(i, machine.Bus.Read(0x7944));
        }
        Assert.Equal(0, machine.Bus.Read(0x7943));
        Assert.Equal(0, machine.Bus.Read(0x7945) & 8);
    }

    [Fact]
    public void ProgramRequiresWriteEnableAndDoesNotMutateSource()
    {
        byte[] source = Enumerable.Repeat((byte)255, 0x20000).ToArray();
        Gpl951xx machine = Opened(source);
        Select(machine, true);
        Transfer(machine, 2);
        Transfer(machine, 0);
        Transfer(machine, 0);
        Transfer(machine, 8);
        Transfer(machine, 0x55);
        Assert.NotNull(machine.RemovableFlash);
        Assert.Equal(255, machine.RemovableFlash.Data.Span[8]);
        Select(machine, false);
        Select(machine, true);
        Transfer(machine, 6);
        Select(machine, false);
        Select(machine, true);
        Transfer(machine, 2);
        Transfer(machine, 0);
        Transfer(machine, 0);
        Transfer(machine, 8);
        Transfer(machine, 0x55);
        Assert.Equal(0x55, machine.RemovableFlash.Data.Span[8]);
        Assert.Equal(255, source[8]);
        Assert.True(machine.RemovableFlash.Dirty);
    }

    [Fact]
    public void ReinsertingTheSameCardContinuesItsTransfer()
    {
        Gpl951xx machine = Opened();
        machine.RunFrame();
        Select(machine, true);
        Transfer(machine, 3);
        Transfer(machine, 0);
        Transfer(machine, 0);
        Transfer(machine, 5);
        machine.Bus.Write(0x7942, 0);
        byte[] checkpoint = machine.CreateCheckpoint();
        Assert.NotNull(machine.RemovableFlash);
        var restored = SyntheticMachine.Create();
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        restored.InsertRemovableFlash(machine.RemovableFlash.Data.Span, new string('A', 64), "card.bin");
        Assert.Equal(new string('A', 64), restored.RemovableFlashHash);
        Assert.Equal("", restored.PendingRemovableFlashHash);
        Assert.Equal(5, restored.Bus.Read(0x7944));
        Assert.Equal(6, Transfer(restored, 0));
        Assert.Equal(5, machine.Bus.Read(0x7944));
        Assert.Equal(6, Transfer(machine, 0));
        Assert.Equal(machine.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    [Fact]
    public void AnotherCardAfterARestoreIsAFreshInsertion()
    {
        Gpl951xx machine = Opened();
        Select(machine, true);
        Transfer(machine, 3);
        Transfer(machine, 0);
        byte[] checkpoint = machine.CreateCheckpoint();
        var restored = SyntheticMachine.Create();
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

        restored.InsertRemovableFlash(new byte[0x20000], new string('B', 64), "other.bin");
        Assert.Equal("", restored.PendingRemovableFlashHash);
        Assert.Equal(0, restored.Bus.Read(0x7943));
    }

    [Fact]
    public void InvalidRestoreRollsBackInsertedCardAndOldCheckpointEjectsIt()
    {
        Gpl951xx machine = Opened();
        machine.RunFrame();
        Select(machine, true);
        Transfer(machine, 6);
        Select(machine, false);
        Select(machine, true);
        Transfer(machine, 2);
        Transfer(machine, 0);
        Transfer(machine, 0);
        Transfer(machine, 8);
        Transfer(machine, 0x55);
        Select(machine, false);
        SpiFlash? card = machine.RemovableFlash;
        Assert.NotNull(card);
        byte[] contents = card.Data.ToArray();
        Assert.True(card.Dirty);
        byte[] before = machine.CreateCheckpoint();
        // Rejected after the whole state was read: seventeen microphone conversions.
        byte[] invalid = before.ToArray();
        invalid[^1] = 17;
        BinaryPrimitives.WriteUInt64LittleEndian(invalid.AsSpan(36),
            PersistenceHash.Compute(invalid.AsSpan(Gpl951xx.CheckpointHeaderSize)));

        Assert.False(machine.TryRestoreCheckpoint(invalid, out string? rejected));
        Assert.Contains("microphone", rejected);
        Assert.Same(card, machine.RemovableFlash);
        Assert.Equal(contents, card.Data.ToArray());
        Assert.Equal(before, machine.CreateCheckpoint());
        Gpl951xx empty = SyntheticMachine.Create();
        empty.RunFrame();
        Assert.True(machine.TryRestoreCheckpoint(empty.CreateCheckpoint(), out _));
        Assert.Null(machine.RemovableFlash);
    }

    [Fact]
    public void ACompletedProgramClearsWriteEnable()
    {
        Gpl951xx machine = Opened(Enumerable.Repeat((byte)255, 0x20000).ToArray());
        Select(machine, true);
        Transfer(machine, 6);
        Select(machine, false);
        ProgramByte(machine, 8, 0x55);
        Select(machine, true);
        Transfer(machine, 5);
        ushort status = Transfer(machine, 0);
        Select(machine, false);
        // No new write enable: a real chip ignores this program.
        ProgramByte(machine, 9, 0x33);

        Assert.Equal(0, status & 2);
        Assert.NotNull(machine.RemovableFlash);
        Assert.Equal(0x55, machine.RemovableFlash.Data.Span[8]);
        Assert.Equal(255, machine.RemovableFlash.Data.Span[9]);
    }

    private static void ProgramByte(Gpl951xx machine, byte address, byte value)
    {
        Select(machine, true);
        Transfer(machine, 2);
        Transfer(machine, 0);
        Transfer(machine, 0);
        Transfer(machine, address);
        Transfer(machine, value);
        Select(machine, false);
    }

    [Fact]
    public void ARejectedRestoreKeepsAnEmptySlotsWiring()
    {
        Gpl951xx empty = SyntheticMachine.Create();
        empty.ConfigureRemovableFlash(2, 12);
        empty.Bus.Write(0x7872, 0x1000);
        Gpl951xx other = SyntheticMachine.Create();
        other.ConfigureRemovableFlash(5, 15);
        other.InsertRemovableFlash(new byte[0x20000], new string('A', 64), "card.bin");
        // Rejected after the card state was read: seventeen microphone conversions.
        byte[] invalid = other.CreateCheckpoint();
        invalid[^1] = 17;
        BinaryPrimitives.WriteUInt64LittleEndian(invalid.AsSpan(36),
            PersistenceHash.Compute(invalid.AsSpan(Gpl951xx.CheckpointHeaderSize)));

        Assert.False(empty.TryRestoreCheckpoint(invalid, out _));
        empty.InsertRemovableFlash(new byte[0x20000], new string('B', 64), "next.bin");
        Select(empty, true);
        Transfer(empty, 0x9f);
        Assert.Equal(0xc2, Transfer(empty, 0));
    }

    private static Gpl951xx Opened(byte[]? image = null)
    {
        Gpl951xx machine = SyntheticMachine.Create();
        machine.ConfigureRemovableFlash(2, 12);
        machine.InsertRemovableFlash(image ?? Enumerable.Range(0, 0x20000).Select(i => (byte)i).ToArray(), new string('A', 64), "card.bin");
        machine.Bus.Write(0x7872, 0x1000);
        return machine;
    }

    private static void Select(Gpl951xx machine, bool selected) => machine.Bus.Write(0x7871, selected ? (ushort)0 : (ushort)0x1000);
    private static ushort Transfer(Gpl951xx machine, ushort value)
    {
        machine.Bus.Write(0x7942, value);
        return machine.Bus.Read(0x7944);
    }
}
