// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class RemovableFlashTests
{
    [Theory]
    [InlineData(0x20000)]
    [InlineData(0x200000)]
    [InlineData(0x400000)]
    public void FullCapacityCardsFitTheCheckpointAndRestore(int size)
    {
        Gpl951xx source = Opened(new byte[size]);
        source.RunFrame();
        byte[] checkpoint = source.CreateCheckpoint();
        Assert.True(checkpoint.Length <= Gpl951xx.MaximumCheckpointSize);
        Gpl951xx destination = SyntheticMachine.Create();
        Assert.True(destination.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.Equal(size, destination.RemovableFlash!.Data.Length);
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
        Assert.Equal(255, machine.RemovableFlash!.Data.Span[8]);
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
    public void CheckpointRestoresCardContentsPendingReadAndIdentity()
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
        Assert.Equal(new string('A', 64), restored.RemovableFlashHash);
        Assert.Equal("card.bin", restored.RemovableFlashName);
        Assert.Equal(machine.RemovableFlash.Data.ToArray(), restored.RemovableFlash!.Data.ToArray());
        Assert.Equal(5, restored.Bus.Read(0x7944));
        Assert.Equal(6, Transfer(restored, 0));
        Assert.Equal(5, machine.Bus.Read(0x7944));
        Assert.Equal(6, Transfer(machine, 0));
        Assert.Equal(machine.CreateCheckpoint(), restored.CreateCheckpoint());
    }

    [Fact]
    public void InvalidRestoreRollsBackInsertedCardAndOldCheckpointEjectsIt()
    {
        Gpl951xx machine = Opened();
        machine.RunFrame();
        byte[] before = machine.CreateCheckpoint();
        byte[] invalid = before.ToArray();
        invalid[^1] ^= 1;
        Assert.False(machine.TryRestoreCheckpoint(invalid, out _));
        Assert.Equal(before, machine.CreateCheckpoint());
        Gpl951xx empty = SyntheticMachine.Create();
        empty.RunFrame();
        Assert.True(machine.TryRestoreCheckpoint(empty.CreateCheckpoint(), out _));
        Assert.Null(machine.RemovableFlash);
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
