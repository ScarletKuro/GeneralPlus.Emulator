// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    private const int BitmapTable = 0x1000;
    private const int BitmapHighBytes = 0x2000;
    private const int TabledPicture = 0x20000;
    private const int Segment = 0x40000;
    private const ushort TabledColor = 0x7c00;
    private const ushort ComputedColor = 0x001f;

    /// <summary>
    /// A 16-bit bitmap page with both horizontal size bits set: its line table leads to one
    /// picture, whose first pixel of line n is red plus n, and its segment starts with another, all blue.
    /// </summary>
    private static ushort[] BitmapPage(ushort control)
    {
        var memory = new ushort[0x80000];
        for (int line = 0; line < 512; line++)
        {
            int start = TabledPicture + (line * 16);
            memory[BitmapTable + line] = (ushort)start;
            memory[BitmapHighBytes + (line / 2)] |= (ushort)((start >> 16) << ((line & 1) * 8));
            memory[Segment + start] = (ushort)(TabledColor + line);
        }

        memory.AsSpan(Segment, TabledPicture).Fill(ComputedColor);
        memory[0x702b] = Segment >> 16;
        memory[0x707f] = 0x43;
        memory[0x7012] = 0x0030;
        memory[0x7013] = control;
        memory[0x7014] = BitmapTable;
        memory[0x7015] = BitmapHighBytes;
        return memory;
    }

    private static uint[] DrawBitmap(ushort[] memory, bool extendedPages)
    {
        var pixels = new uint[320 * 240];
        new VideoRenderer(memory)
            .Render(memory, new ushort[4096], new ushort[4096], pixels, 320, 240, extendedPages);
        return pixels;
    }

    /// <summary>Only a page that takes its attributes from the registers has its lines computed.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegisterModeDecidesWhetherABitmapHasALineTable(bool extendedPages)
    {
        Assert.Equal(0xffff0000, DrawBitmap(BitmapPage(0x89), extendedPages)[0]);
        Assert.Equal(0xff0000ff, DrawBitmap(BitmapPage(0x8b), extendedPages)[0]);
    }

    /// <summary>At rate 0x10, half of 0x20, each line of a tile page or bitmap covers two.</summary>
    [Fact]
    public void VerticalCompressionChoosesABitmapsLines()
    {
        ushort[] plain = BitmapPage(0x89);
        ushort[] compressed = BitmapPage(0x89 | 0x40);
        compressed[0x701c] = 0x10;

        uint[] lines = [.. Enumerable.Range(0, 240).Select(line => DrawBitmap(plain, true)[line * 320])];
        uint[] drawn = DrawBitmap(compressed, true);

        uint[] shown = [.. Enumerable.Range(0, 240).Select(line => drawn[line * 320])];
        Assert.NotEqual(lines, shown);
        Assert.Equal(lines[..100], Enumerable.Range(0, 100).Select(line => shown[line * 2]));
    }
}
