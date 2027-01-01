// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class BlinkerTests
{
    private const uint PortCData = 0x7870;
    private const uint PortCBuffer = 0x7871;
    private const uint PortCDirection = 0x7872;
    private const uint PortCAttribute = 0x7873;
    private const ushort Stops = 0x0202;
    private const ushort Output = 0x1000;

    /// <summary>A half-period of 100 ms is three frames of 33 ms.</summary>
    private static Gpl162xx Chip()
    {
        var image = new byte[0x20000];
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41); // jump to self
        var chip = new Gpl162xx(image, CartridgeFormat.Rom);
        chip.ConnectBlinker(new PortPin(2, 12), 100, new PortPin(2, 1), new PortPin(2, 9));
        return chip;
    }

    private static bool High(Gpl162xx chip) => (chip.Read(PortCData) & Output) != 0;

    private static int Changes(Gpl162xx chip, int frames)
    {
        int changes = 0;
        bool level = High(chip);
        for (int frame = 0; frame < frames; frame++)
        {
            chip.RunFrame();
            if (High(chip) != level)
            {
                level = !level;
                changes++;
            }
        }
        return changes;
    }

    [Fact]
    public void ItTogglesOnlyWhileEveryStopPinIsDrivenLow()
    {
        Gpl162xx chip = Chip();
        Assert.False(High(chip));
        Assert.Equal(0, Changes(chip, 30)); // undriven

        chip.Write(PortCAttribute, Stops);
        chip.Write(PortCDirection, Stops);
        Assert.InRange(Changes(chip, 30), 9, 10);

        chip.Write(PortCBuffer, 0x0002);
        Assert.False(High(chip));
        Assert.Equal(0, Changes(chip, 30));
    }

    [Fact]
    public void StartingBeginsWithALowHalfPeriod()
    {
        Gpl162xx chip = Chip();
        chip.Write(PortCAttribute, Stops);
        chip.Write(PortCDirection, Stops);
        chip.RunFrame();
        chip.RunFrame();
        Assert.False(High(chip));
        chip.RunFrame();
        chip.RunFrame();
        Assert.True(High(chip));
    }

    [Fact]
    public void ACheckpointAndAResetKeepItsPhase()
    {
        Gpl162xx saved = Chip();
        saved.RunFrame();
        saved.Write(PortCAttribute, Stops);
        saved.Write(PortCDirection, Stops);
        saved.RunFrame();
        saved.RunFrame();
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx restored = Chip();
        Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);
        for (int frame = 0; frame < 12; frame++)
        {
            Assert.Equal(High(saved), High(restored));
            saved.RunFrame();
            restored.RunFrame();
        }

        restored.Reset();
        Assert.Equal(Chip().CreateCheckpoint(), restored.CreateCheckpoint());
    }
}
