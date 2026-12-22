// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class FrameBufferTests
{
    private const uint Red = 0xffff0000;
    private const uint Blue = 0xff0000ff;
    private const uint Black = 0xff000000;
    private const uint UpperBuffer = 0x408000;
    private const uint LowerBuffer = 0x100000;

    private static Gpl162xx Chip()
    {
        var image = new byte[2 * 528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x300);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41); // jump to self
        var chip = new Gpl162xx(image);
        // One tile layer whose first tile is a solid colour, palette entry 3.
        chip.Write(0x707f, 0xc3);
        chip.Write(0x7013, 10);
        chip.Write(0x7014, 0x1234);
        chip.Write(0x70b4, 3);
        chip.Write(0x31234, 1);
        chip.Write(8, 0xffff);
        return chip;
    }

    private static void Select(Gpl162xx chip, uint register, uint address)
    {
        chip.Write(register, (ushort)address);
        chip.Write(register + 1, (ushort)(address >> 16));
    }

    private static void Draw(Gpl162xx chip, uint buffer, ushort color)
    {
        chip.Write(0x7303, color);
        Select(chip, 0x707a, buffer);
        chip.Write(0x707c, 1);
    }

    [Theory]
    [InlineData(UpperBuffer)]
    [InlineData(LowerBuffer)]
    public void TheScreenShowsTheInputBufferUntilFirmwareSelectsAnother(uint first)
    {
        const uint second = 0x424000;
        Gpl162xx chip = Chip();
        Draw(chip, first, 0x7c00);
        Select(chip, 0x7078, first);
        chip.RunFrame();
        Assert.Equal(Red, chip.Pixels[0]);

        // A palette change alone, then a finished but unselected picture, stay invisible.
        chip.Write(0x7303, 0x001f);
        chip.RunFrame();
        Assert.Equal(Red, chip.Pixels[0]);
        Draw(chip, second, 0x001f);
        chip.RunFrame();
        Assert.Equal(Red, chip.Pixels[0]);

        Select(chip, 0x7078, second);
        chip.RunFrame();
        Assert.Equal(Blue, chip.Pixels[0]);
        Assert.Empty(chip.UnmodelledFeatures);
    }

    [Fact]
    public void WithoutFrameBaseModeTheScreenFollowsTheRegisters()
    {
        Gpl162xx chip = Chip();
        chip.Write(0x707f, 0x43);
        Draw(chip, LowerBuffer, 0x7c00);
        chip.RunFrame();
        Assert.Equal(Red, chip.Pixels[0]);
        Assert.Equal(0, chip.Read(LowerBuffer));
        chip.Write(0x7303, 0x001f);
        chip.RunFrame();
        Assert.Equal(Blue, chip.Pixels[0]);
    }

    [Fact]
    public void DmaReachesBuffersAboveTheProcessorsAddresses()
    {
        Gpl162xx chip = Chip();
        chip.Write(0x5000, 0xf800);
        CopyWord(chip, 0x5000, UpperBuffer);
        Assert.Equal(0, chip.Read(UpperBuffer & 0x3fffff));
        Select(chip, 0x7078, UpperBuffer);
        chip.RunFrame();
        Assert.Equal(Red, chip.Pixels[0]);
        Assert.Equal(Black, chip.Pixels[1]);
        CopyWord(chip, UpperBuffer, 0x5001);
        Assert.Equal(0xf800, chip.Read(0x5001));
    }

    private static void CopyWord(Gpl162xx chip, uint source, uint destination)
    {
        chip.Write(0x7a80, 1);
        chip.Write(0x7a81, (ushort)source);
        chip.Write(0x7a84, (ushort)(source >> 16));
        chip.Write(0x7a82, (ushort)destination);
        chip.Write(0x7a85, (ushort)(destination >> 16));
        chip.Write(0x7a83, 1);
    }

    [Fact]
    public void ARestoredMachineShowsTheSamePictureAndKeepsTheHiddenOne()
    {
        Gpl162xx original = Chip();
        Draw(original, UpperBuffer, 0x7c00);
        Draw(original, 0x424000, 0x001f);
        Select(original, 0x7078, UpperBuffer);
        original.RunFrame();
        Gpl162xx restored = Chip();
        Assert.True(restored.TryRestoreCheckpoint(original.CreateCheckpoint(), out string? error), error);
        Assert.Equal(original.Pixels, restored.Pixels);
        Assert.Equal(original.CreateDiagnosticState(), restored.CreateDiagnosticState());
        Select(restored, 0x7078, 0x424000);
        restored.RunFrame();
        Assert.Equal(Blue, restored.Pixels[0]);
    }

    [Theory]
    [InlineData(0x01c3, UpperBuffer, "frame buffer format")]
    [InlineData(0x00c3, 0x7f00000u, "frame buffer address")]
    public void ReportsWhatIsNotModelled(ushort control, uint buffer, string feature)
    {
        Gpl162xx chip = Chip();
        chip.Write(0x707f, control);
        Draw(chip, buffer, 0x7c00);
        Assert.Equal([feature], chip.UnmodelledFeatures);
    }
}
