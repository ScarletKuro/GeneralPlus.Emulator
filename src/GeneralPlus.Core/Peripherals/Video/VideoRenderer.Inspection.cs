// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>What the registers describe, decoded by the code that draws it.</summary>
public sealed partial class VideoRenderer
{
    // Scroll, attribute, high segment and low segment registers of each page, as Render passes them.
    private static readonly (int Scroll, int Attributes, int SegmentHigh, int SegmentLow)[] PageRegisters =
    [
        (0x7010, 0x7012, 0x702b, 0x7020),
        (0x7016, 0x7018, 0x702c, 0x7021),
        (0x7000, 0x7004, 0x702e, 0x7023),
        (0x7008, 0x700c, 0x702f, 0x7024)
    ];

    internal VideoPage[] DescribePages(ushort[] registers, bool extendedPages)
    {
        SetVideoControl(registers[0x707f]);
        _paletteSelection = (registers[0x703a] & 0x10) != 0;
        var pages = new VideoPage[extendedPages ? 4 : 3];
        for (int index = 0; index < pages.Length; index++)
        {
            pages[index] = DescribePage(registers, index, extendedPages);
        }
        return pages;
    }

    private VideoPage DescribePage(ushort[] registers, int index, bool extendedPages)
    {
        (int scroll, int attributeRegister, int segmentHigh, int segmentLow) = PageRegisters[index];
        ushort attributes = registers[attributeRegister];
        ushort control = registers[attributeRegister + 1];
        int mapHigh = extendedPages ? 0x70b4 + (2 * index) : 0;
        int pageSize = PageSize(attributes, extendedPages ? registers[0x70b0 + index] : (ushort)0);
        int smallestTile = pageSize < 4 ? 8 : 32;
        int tileWidth = smallestTile << ((attributes >> 4) & 3);
        int tileHeight = smallestTile << ((attributes >> 6) & 3);
        int bitsPerPixel = (control & 0x81) == 0x81 ? 16 : ((attributes & 3) + 1) << 1;
        return new VideoPage
        {
            Number = index + 1,
            Enabled = PagePriority(attributes, control) >= 0,
            Priority = (attributes >> 12) & 3,
            Attributes = attributes,
            Control = control,
            Width = PageWidth(pageSize),
            Height = PageHeight(pageSize),
            TileWidth = tileWidth,
            TileHeight = tileHeight,
            BitsPerPixel = bitsPerPixel,
            ScrollX = registers[scroll],
            ScrollY = registers[scroll + 1],
            MapAddress = registers[attributeRegister + 2] | (extendedPages ? (uint)registers[mapHigh] << 16 : 0),
            AttributeMapAddress = registers[attributeRegister + 3] | (extendedPages ? (uint)registers[mapHigh + 1] << 16 : 0),
            GraphicsAddress = SegmentAddress(registers[segmentHigh], registers[segmentLow]),
            WordsPerTile = (_videoControl & 4) != 0 ? 8 : bitsPerPixel * tileWidth / 16 * tileHeight,
            PaletteBase = TextPalette(registers[segmentHigh]),
            ScrollRegister = scroll,
            AttributeRegister = attributeRegister,
            SegmentHighRegister = segmentHigh,
            SegmentLowRegister = segmentLow,
            MapHighRegister = mapHigh
        };
    }

    private uint SegmentAddress(ushort high, ushort low)
    {
        return (_videoControl & 0x40) != 0 ? ((uint)(high & 0x7ff) << 16) | low : (uint)low * 64;
    }

    /// <summary>The sprites a picture of these registers has; one with them must have been drawn.</summary>
    internal VideoSprite[] DescribeSprites(ushort[] registers, ushort[] spriteRam)
    {
        uint graphics = SegmentAddress(registers[0x702d], registers[0x7022]);
        var sprites = new List<VideoSprite>();
        int limit = SpriteLimit();
        for (int index = 0; index < limit; index++)
        {
            int priority = (spriteRam[(index * 4) + 3] >> 12) & 3;
            if (TryPrepareSprite(registers[0x703a], priority, index * 4, spriteRam, out PreparedSprite sprite))
            {
                sprites.Add(new VideoSprite
                {
                    Index = index,
                    Priority = priority,
                    Tile = sprite.Tile,
                    GraphicsAddress = graphics + ((uint)sprite.WordsPerTile * sprite.Tile),
                    X = OnScreen(sprite.X, sprite.DrawWidth),
                    Y = OnScreen(sprite.FirstLine, sprite.DrawHeight),
                    Width = sprite.TileWidth,
                    Height = sprite.TileHeight,
                    DrawWidth = sprite.DrawWidth,
                    DrawHeight = sprite.DrawHeight,
                    Angle = sprite.Angle,
                    Mosaic = sprite.MosaicMask + 1,
                    BitsPerPixel = sprite.BitsPerPixel,
                    PaletteOffset = (int)sprite.PaletteOffset,
                    FlipX = sprite.FlipX,
                    FlipY = sprite.FlipY,
                    Blend = sprite.Blend,
                    BlendLevel = sprite.BlendLevel
                });
            }
        }
        return [.. sprites];
    }

    // A sprite that wraps around the coordinate space starts left of or above the screen.
    private static int OnScreen(int position, int size)
    {
        return position + size > SpriteCoordinateMask + 1 ? position - SpriteCoordinateMask - 1 : position;
    }

    /// <summary>A tile of a page; a picture with the page's registers must have been drawn.</summary>
    internal VideoTile DescribeTile(VideoPage page, int cell)
    {
        uint map = page.MapAddress + (page.SingleTile ? 0 : (uint)cell);
        uint tile = ReadMemory(map);
        ReadTileAttributes(page.AttributeMapAddress, (uint)cell, page.BitsPerPixel, page.Attributes, page.Control, ref tile,
            out uint attributes, out uint control, out uint paletteOffset);
        int columns = page.Width / page.TileWidth;
        return new VideoTile(cell % columns, cell / columns, tile, map, page.GraphicsAddress + ((uint)page.WordsPerTile * tile),
            page.PaletteBase + (int)paletteOffset, (attributes & 4) != 0, (attributes & 8) != 0, (control & 0x100) != 0);
    }
}
