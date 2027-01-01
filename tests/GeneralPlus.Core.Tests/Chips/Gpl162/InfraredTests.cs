// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class InfraredTests
{
    private const uint PortCData = 0x7870;
    private const uint PortCBuffer = 0x7871;
    private const uint PortCDirection = 0x7872;
    private const uint PortCAttribute = 0x7873;
    private const ushort Led = 0x0040;
    private const ushort Receiver = 0x0080;

    private static Gpl162xx Chip()
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41); // jump to self
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectInfrared(new PortPin(2, 6), new PortPin(2, 7));
        return chip;
    }

    [Fact]
    public void TheReceiverPullsItsPinLowOnlyWhileItDetectsLight()
    {
        Gpl162xx chip = Chip();
        chip.Buttons[2] = 0;
        Assert.Equal(Receiver, chip.Read(PortCData));

        bool light = false;
        chip.InfraredReceived = _ => light;
        Assert.Equal(Receiver, chip.Read(PortCData));
        light = true;
        Assert.Equal(0, chip.Read(PortCData));
    }

    [Fact]
    public void TheLedReportsOnlyChangesOfADrivenPin()
    {
        Gpl162xx chip = Chip();
        int changes = 0;
        chip.InfraredLedChanged = _ => changes++;

        chip.Write(PortCBuffer, Led);
        Assert.Equal(0, changes); // still an input
        chip.Write(PortCAttribute, Led);
        chip.Write(PortCDirection, Led);
        Assert.Equal(1, changes);
        chip.Write(PortCData, Led | 0x0100);
        Assert.Equal(1, changes); // another pin
        chip.Write(PortCData, 0);
        Assert.Equal(2, changes);
    }

    [Fact]
    public void ResetAndRestoreAreNoFlashes()
    {
        Gpl162xx chip = Chip();
        chip.Write(PortCAttribute, Led);
        chip.Write(PortCDirection, Led);
        chip.Write(PortCData, Led);
        byte[] lit = chip.CreateCheckpoint();
        chip.Write(PortCData, 0);
        int changes = 0;
        chip.InfraredLedChanged = _ => changes++;

        Assert.True(chip.TryRestoreCheckpoint(lit, out string? error), error);
        chip.Write(PortCData, Led);
        Assert.Equal(0, changes); // still on
        chip.Reset();
        chip.Write(PortCData, 0);
        Assert.Equal(0, changes); // off since the reset
        chip.Write(PortCAttribute, Led);
        chip.Write(PortCDirection, Led);
        chip.Write(PortCData, Led);
        Assert.Equal(1, changes);
    }

    [Fact]
    public void ThePinsMustDiffer()
    {
        Gpl162xx chip = Chip();

        Assert.Throws<ArgumentOutOfRangeException>(() => chip.ConnectInfrared(new PortPin(2, 6), new PortPin(2, 6)));
    }
}
