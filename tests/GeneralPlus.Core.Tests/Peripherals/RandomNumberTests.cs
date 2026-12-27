// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals;

/// <summary>P_Random0 and P_Random1 on both chips.</summary>
public sealed class RandomNumberTests
{
    private const uint First = 0x70e0;
    private const uint Last = 0x70e1;

    private static IMachine Machine(bool gpl951)
    {
        if (gpl951)
        {
            return SyntheticMachine.Create();
        }
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        return new Gpl162xx(image);
    }

    private static ushort Read(IMachine machine, uint address)
    {
        return machine is Gpl951xx gpl951 ? gpl951.Bus.Read(address) : ((Gpl162xx)machine).Read(address);
    }

    private static void Write(IMachine machine, uint address, ushort value)
    {
        if (machine is Gpl951xx gpl951)
        {
            gpl951.Bus.Write(address, value);
        }
        else
        {
            ((Gpl162xx)machine).Write(address, value);
        }
    }

    private static ushort[] Words(IMachine machine, uint address, int count)
    {
        return Enumerable.Range(0, count).Select(_ => Read(machine, address)).ToArray();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EachRegisterStepsItsOwnSequenceFromItsDefault(bool gpl951)
    {
        IMachine machine = Machine(gpl951);

        Assert.Equal([0x1418, 0x2830, 0x5061, 0x20c3], Words(machine, First, 4));
        Assert.Equal([0x1658, 0x2cb0, 0x5961, 0x32c3], Words(machine, Last, 4));

        machine.Reset();
        Assert.Equal(0x1418, Read(machine, First));
        Assert.Equal(0x1658, Read(machine, Last));
    }

    [Theory]
    [InlineData(true, First)]
    [InlineData(true, Last)]
    [InlineData(false, First)]
    [InlineData(false, Last)]
    public void EveryNonzeroWordComesOnceInAPeriod(bool gpl951, uint register)
    {
        IMachine machine = Machine(gpl951);
        ushort[] words = Words(machine, register, 0x7fff);

        Assert.Equal(0x7fff, words.Distinct().Count());
        Assert.All(words, word => Assert.InRange(word, 1, 0x7fff));
        Assert.Equal(words[0], Read(machine, register));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FirmwareSeedsOneRegisterWithoutTheOther(bool gpl951)
    {
        IMachine machine = Machine(gpl951);
        Write(machine, First, 0xc001);

        Assert.Equal([0x4001, 0x0003, 0x0006], Words(machine, First, 3));
        Assert.Equal(0x1658, Read(machine, Last));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InspectionShowsTheNextWordWithoutStepping(bool gpl951)
    {
        IMachine machine = Machine(gpl951);
        Read(machine, First);

        Assert.Equal(0x2830, machine.Peek(First));
        Assert.Equal(0x2830, machine.Peek(First));
        Assert.Equal(0x2830, Read(machine, First));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ACheckpointKeepsBothWordsEvenAtZero(bool gpl951)
    {
        IMachine source = Machine(gpl951);
        Write(source, First, 0);
        Words(source, Last, 5);
        IMachine restored = Machine(gpl951);

        Assert.True(restored.TryRestoreCheckpoint(source.CreateCheckpoint(), out string? error), error);

        Assert.Equal(0, Read(restored, First));
        Assert.Equal(Words(source, Last, 8), Words(restored, Last, 8));
    }

    /// <summary>A released save holds another generator's state, whose halves may be zero; these registers would stay there.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AReleasedCheckpointNeverStopsTheSequence(bool gpl951)
    {
        IMachine source = Machine(gpl951);
        Write(source, First, 0);
        Write(source, Last, 0);
        // 4.0.0-preview.4 wrote layout 13 with this generator, whose registers firmware may set to zero.
        IEnumerable<uint> versions = gpl951
            ? Gpl951xx.ReleasedCheckpointVersions.Where(version => version < 13)
            : Gpl162xx.ReleasedCheckpointVersions;
        foreach (uint version in versions)
        {
            byte[] released = source is Gpl951xx spi
                ? spi.CreateCheckpoint(version)
                : ((Gpl162xx)source).CreateCheckpoint(version);
            IMachine restored = Machine(gpl951);

            Assert.True(restored.TryRestoreCheckpoint(released, out string? error), error);

            Assert.Equal(0x1418, Read(restored, First));
            Assert.Equal(0x1658, Read(restored, Last));
        }
    }
}
