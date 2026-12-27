// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

public sealed class PanelTests
{
    private const uint PanelControl = 0x7050;
    private const uint LastRow = 0x706d;
    private const uint LastColumn = 0x706f;
    private const uint VideoControl = 0x707f;

    private static Gpl162xx Chip(ushort control, ushort row, ushort column)
    {
        var chip = new Gpl162xx(new byte[0x20000], CartridgeFormat.Rom);
        chip.Write(PanelControl, control);
        chip.Write(LastRow, row);
        chip.Write(LastColumn, column);
        return chip;
    }

    [Theory]
    [InlineData(1, 0x80, 0x9f, 160, 128)]
    [InlineData(1, 0xf0, 0x140, 320, 240)]
    [InlineData(1, 0, 0, 320, 240)]
    [InlineData(0, 0x80, 0x9f, 320, 240)]
    public void ThePictureHasTheSizeOfThePanelsWindow(ushort control, ushort row, ushort column, int width, int height)
    {
        Gpl162xx chip = Chip(control, row, column);
        chip.Render();
        Assert.Equal((width, height), (chip.PixelWidth, chip.PixelHeight));
        Assert.Equal(width * height, chip.Pixels.Length);
    }

    [Fact]
    public void TheWindowShowsTheTopLeftOfTheWholePicture()
    {
        Gpl162xx whole = Chip(1, 0xf0, 0x140);
        Gpl162xx window = Chip(1, 0x80, 0x9f);
        foreach (Gpl162xx chip in new[] { whole, window })
        {
            // One layer of 8 x 8 tiles whose dots and numbers differ all over the picture.
            const uint Map = 0x1000;
            for (uint i = 0; i < 0x1000; i++)
            {
                chip.Write(Map + i, (ushort)(i % 61));
            }
            for (uint i = 0; i < 0x800; i++)
            {
                chip.Write(i, (ushort)(i * 40503));
            }
            for (uint i = 0; i < 16; i++)
            {
                chip.Write(0x7300 + i, (ushort)(i * 0x0842));
            }
            chip.Write(VideoControl, 0x0041);
            chip.Write(0x7012, 0x0001);
            chip.Write(0x7013, 0x000a);
            chip.Write(0x7014, (ushort)Map);
            chip.Render();
        }
        for (int row = 0; row < 128; row++)
        {
            Assert.Equal(whole.Pixels.AsSpan(row * 320, 160), window.Pixels.AsSpan(row * 160, 160));
        }
        Assert.True(window.Pixels.Distinct().Count() > 4);
    }

    [Fact]
    public void ResetShowsTheWholePicture()
    {
        Gpl162xx chip = Chip(1, 0x80, 0x9f);
        chip.Render();
        chip.Reset();
        Assert.Equal((320, 240), (chip.PixelWidth, chip.PixelHeight));
    }
}
