// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class NfcReaderTests
{
    private const byte CommandRegister = 0x01;
    private const byte FifoRegister = 0x02;
    private const byte FifoLengthRegister = 0x04;
    private const byte ControlRegister = 0x09;
    private const byte BitFramingRegister = 0x0f;
    private const byte Transceive = 0x1e;

    private static NfcTag Tag()
    {
        return new NfcTag([4, 1, 2, 3, 4, 5, 6], new byte[32], new byte[4], new byte[2], 6);
    }

    private static void Write(NfcReader reader, byte register, params ReadOnlySpan<byte> values)
    {
        reader.Deselect();
        reader.Transfer((byte)(register << 1));
        foreach (byte value in values)
        {
            reader.Transfer(value);
        }
        reader.Deselect();
    }

    private static byte[] Read(NfcReader reader, byte register, int count)
    {
        reader.Deselect();
        reader.Transfer((byte)(0x80 | (register << 1)));
        var values = new byte[count];
        for (int index = 0; index < count; index++)
        {
            values[index] = reader.Transfer((byte)(index + 1 < count ? 0x80 | (register << 1) : 0));
        }
        reader.Deselect();
        return values;
    }

    [Fact]
    public void TransceivePutsTheTagsAnswerInTheFifo()
    {
        var reader = new NfcReader();
        Write(reader, BitFramingRegister, 7);
        Write(reader, FifoRegister, 0x26);
        Write(reader, CommandRegister, Transceive);
        Assert.Equal([0], Read(reader, FifoLengthRegister, 1));

        reader.Present(Tag());
        Write(reader, FifoRegister, 0x26);
        Write(reader, CommandRegister, Transceive);
        Assert.Equal([2], Read(reader, FifoLengthRegister, 1));
        Assert.Equal([0x44, 0x00], Read(reader, FifoRegister, 2));
        Assert.Equal([0], Read(reader, FifoLengthRegister, 1));

        Write(reader, FifoRegister, 1, 2, 3);
        Write(reader, ControlRegister, 1);
        Assert.Equal([0], Read(reader, FifoLengthRegister, 1));
    }

    [Fact]
    public void CheckpointsKeepTheReaderButNotTheTag()
    {
        Gpl951xx source = SyntheticMachine.Create();
        source.ConfigureNfcReader(2, 12);
        Assert.NotNull(source.NfcReader);
        source.NfcReader.Present(Tag());
        Write(source.NfcReader, FifoRegister, 5, 6);
        byte[] checkpoint = source.CreateCheckpoint();

        Gpl951xx destination = SyntheticMachine.Create();
        destination.ConfigureNfcReader(2, 12);
        Assert.True(destination.TryRestoreCheckpoint(checkpoint, out string? error), error);
        Assert.NotNull(destination.NfcReader);
        Assert.Null(destination.NfcReader.Tag);
        Assert.Equal(checkpoint, destination.CreateCheckpoint());
        Assert.Equal([5, 6], Read(destination.NfcReader, FifoRegister, 2));
    }

    // Boards that gained a reader after a release still resume that release's saves.
    [Fact]
    public void ReleasedCheckpointsRestoreWithTheReaderReset()
    {
        foreach (uint version in Gpl951xx.ReleasedCheckpointVersions)
        {
            byte[] released = SyntheticMachine.Create().CreateCheckpoint(version);
            Gpl951xx machine = SyntheticMachine.Create();
            machine.ConfigureNfcReader(2, 12);
            Assert.NotNull(machine.NfcReader);
            Write(machine.NfcReader, FifoRegister, 5, 6);
            Assert.True(machine.TryRestoreCheckpoint(released, out string? error), error);
            Assert.Equal([0], Read(machine.NfcReader, FifoLengthRegister, 1));
        }
    }
}
