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

    /// <summary>Only a write that starts a drawing is followed by its interrupt.</summary>
    [Theory]
    [InlineData(0x43)] // buffers off: nothing starts
    [InlineData(0xc3)] // starts, and ends after the buffers are switched off
    public void AStartFromBeforeTheModeIsNotADrawing(ushort control)
    {
        const ushort blank = 1;
        Gpl162xx chip = Chip();
        chip.Write(0x7062, 0);
        Select(chip, 0x707a, UpperBuffer);
        chip.Write(0x707f, control);
        chip.Write(0x707c, 1);
        chip.Write(0x707f, 0x43);
        chip.RunFrame();
        chip.Write(0x7063, 0xffff);

        chip.Write(0x707f, 0xc3);
        chip.RunFrame();
        Assert.Equal(0, chip.Read(0x7063) & blank);
        chip.Write(0x707c, 1);
        chip.RunFrame();
        Assert.Equal(blank, chip.Read(0x7063) & blank);
    }

    /// <summary>Firmware that draws every second field swaps its buffers at each of these interrupts.</summary>
    [Fact]
    public void TheBlankInterruptTellsThatAStartedPictureIsFinished()
    {
        const ushort blank = 1;
        Gpl162xx chip = Chip();
        chip.RunFrame();
        chip.Write(0x7063, 0xffff);
        chip.RunFrame();
        Assert.Equal(0, chip.Read(0x7063) & blank);

        Draw(chip, LowerBuffer, 0x7c00);
        Assert.Equal(0, chip.Read(0x7063) & blank);
        chip.RunFrame();
        Assert.Equal(blank, chip.Read(0x7063) & blank);

        chip.Write(0x7063, blank);
        chip.RunFrame();
        Assert.Equal(0, chip.Read(0x7063) & blank);
    }

    /// <summary>Each line is stored before the next is drawn, so a buffer over the tile map changes the later ones.</summary>
    [Theory]
    [InlineData(LowerBuffer, 0xf800)]
    [InlineData(0x31234, 0)]
    public void LinesAreStoredAsTheyAreDrawn(uint buffer, int second)
    {
        Gpl162xx chip = Chip();
        chip.Write(9, 0xffff);
        Draw(chip, buffer, 0x7c00);
        Assert.Equal((0xf800, second), (chip.Peek(buffer), chip.Peek(buffer + 320)));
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

    /// <summary>Interlaced VGA draws every second line, and the start register tells which come next.</summary>
    [Fact]
    public void EachStartDrawsOneFieldOfAnInterlacedPicture()
    {
        const int width = 640;
        Gpl162xx chip = Chip();
        chip.Write(0x707f, 0xd3);
        // The tile's second line, too.
        chip.Write(9, 0xffff);
        Select(chip, 0x7078, LowerBuffer);
        Assert.Equal(0x8000, chip.Read(0x707c));
        Draw(chip, LowerBuffer, 0x7c00);
        // The field changes once the started one is finished, and only then.
        Assert.Equal(0x8000, chip.Read(0x707c));
        chip.RunFrame();
        Assert.Equal(0xc000, chip.Read(0x707c));
        chip.RunFrame();
        Assert.Equal(0xc000, chip.Read(0x707c));
        Assert.Equal((0xf800, 0), (chip.Peek(LowerBuffer), chip.Peek(LowerBuffer + width)));

        Draw(chip, LowerBuffer, 0x001f);
        Assert.Equal((0xf800, 0x001f), (chip.Peek(LowerBuffer), chip.Peek(LowerBuffer + width)));
        chip.RunFrame();
        Assert.Equal(0x8000, chip.Read(0x707c));
        Assert.Empty(chip.UnmodelledFeatures);
    }

    /// <summary>The TV reads the buffer on its own, so its frame's end is an interrupt apart from the drawing's.</summary>
    [Theory]
    [InlineData(0x43, 0x0801, 0x0000)]
    [InlineData(0xc3, 0x0001, 0x0800)]
    public void WithFrameBuffersTheFrameEndFollowsTheBlank(ushort control, int atBlank, int afterBlank)
    {
        const int flags = 0x0801;
        Gpl162xx chip = Chip();
        chip.Write(0x707f, control);
        long blanks = chip.VerticalBlanks;
        while (chip.VerticalBlanks == blanks)
        {
            chip.Write(0x7063, flags);
            chip.Write(0x707c, 1);
            chip.StepInstruction();
        }
        Assert.Equal(atBlank, chip.Read(0x7063) & flags);
        chip.Write(0x7063, flags);
        Assert.Equal(0, chip.Read(0x7063) & flags & ~afterBlank);

        blanks = chip.VerticalBlanks;
        int seen = 0;
        while (chip.VerticalBlanks == blanks)
        {
            seen |= chip.Read(0x7063) & flags;
            chip.StepInstruction();
        }
        Assert.Equal(afterBlank, seen);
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
