// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>A background page as the PPU registers describe it, for diagnostics.</summary>
public sealed record VideoPage
{
    /// <summary>Page number, 1 to 4.</summary>
    public required int Number { get; init; }

    /// <summary>Whether the page is drawn.</summary>
    public required bool Enabled { get; init; }

    /// <summary>Drawing priority, 0 to 3; higher ones cover lower ones.</summary>
    public required int Priority { get; init; }

    /// <summary>Attribute register.</summary>
    public required ushort Attributes { get; init; }

    /// <summary>Control register.</summary>
    public required ushort Control { get; init; }

    /// <summary>Width of the page in pixels, at which it wraps.</summary>
    public required int Width { get; init; }

    /// <summary>Height of the page in pixels, at which it wraps.</summary>
    public required int Height { get; init; }

    /// <summary>Width of a tile in pixels; a bitmap has none.</summary>
    public required int TileWidth { get; init; }

    /// <summary>Height of a tile in pixels; a bitmap has none.</summary>
    public required int TileHeight { get; init; }

    /// <summary>Bits per pixel; 16 for a bitmap that holds colours instead of palette entries.</summary>
    public required int BitsPerPixel { get; init; }

    /// <summary>Horizontal scroll register.</summary>
    public required ushort ScrollX { get; init; }

    /// <summary>Vertical scroll register.</summary>
    public required ushort ScrollY { get; init; }

    /// <summary>Word address of the tile map, or of a bitmap's line addresses.</summary>
    public required uint MapAddress { get; init; }

    /// <summary>Word address of the tiles' own attributes, or of the high bytes of a bitmap's line addresses.</summary>
    public required uint AttributeMapAddress { get; init; }

    /// <summary>Word address of the graphics segment.</summary>
    public required uint GraphicsAddress { get; init; }

    /// <summary>Words from one tile number to the next.</summary>
    public required int WordsPerTile { get; init; }

    /// <summary>First palette entry of the page's 256 colours.</summary>
    public required int PaletteBase { get; init; }

    /// <summary>Address of the horizontal scroll register; the vertical one follows it.</summary>
    public required int ScrollRegister { get; init; }

    /// <summary>Address of the attribute register; control, map and attribute map pointers follow it.</summary>
    public required int AttributeRegister { get; init; }

    /// <summary>Address of the high graphics segment register.</summary>
    public required int SegmentHighRegister { get; init; }

    /// <summary>Address of the low graphics segment register.</summary>
    public required int SegmentLowRegister { get; init; }

    /// <summary>Address of the high word of the map pointer, or zero on a chip without it.</summary>
    public required int MapHighRegister { get; init; }

    /// <summary>Whether the page is a bitmap rather than a map of tiles.</summary>
    public bool Bitmap => (Control & 1) != 0;

    /// <summary>Whether the first map entry stands for all of them.</summary>
    public bool SingleTile => (Control & 4) != 0;

    /// <summary>Tiles in the map.</summary>
    public int Cells => Bitmap ? 0 : Width / TileWidth * (Height / TileHeight);
}
