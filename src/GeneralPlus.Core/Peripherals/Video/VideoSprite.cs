// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>A sprite as sprite RAM and the PPU registers describe it, for diagnostics.</summary>
public sealed record VideoSprite
{
    /// <summary>Its place in sprite RAM; within a priority, later sprites cover earlier ones.</summary>
    public required int Index { get; init; }

    /// <summary>Drawing priority, 0 to 3; sprites cover the pages of their own priority.</summary>
    public required int Priority { get; init; }

    /// <summary>Tile number.</summary>
    public required uint Tile { get; init; }

    /// <summary>Word address of its graphics.</summary>
    public required uint GraphicsAddress { get; init; }

    /// <summary>Screen column of its left edge, before rotation.</summary>
    public required int X { get; init; }

    /// <summary>Screen line of its top edge, before rotation.</summary>
    public required int Y { get; init; }

    /// <summary>Width of its graphics in pixels.</summary>
    public required int Width { get; init; }

    /// <summary>Height of its graphics in pixels.</summary>
    public required int Height { get; init; }

    /// <summary>Width on the screen, zoomed.</summary>
    public required int DrawWidth { get; init; }

    /// <summary>Height on the screen, zoomed.</summary>
    public required int DrawHeight { get; init; }

    /// <summary>Clockwise turn in steps of 5.625 degrees, 0 to 63.</summary>
    public required int Angle { get; init; }

    /// <summary>Width and height in graphics pixels of the blocks its mosaic draws; 1 without mosaic.</summary>
    public required int Mosaic { get; init; }

    /// <summary>Bits per pixel.</summary>
    public required int BitsPerPixel { get; init; }

    /// <summary>Its first palette entry.</summary>
    public required int PaletteOffset { get; init; }

    /// <summary>Whether it is mirrored left to right.</summary>
    public required bool FlipX { get; init; }

    /// <summary>Whether it is mirrored top to bottom.</summary>
    public required bool FlipY { get; init; }

    /// <summary>Whether it mixes with what lies below.</summary>
    public required bool Blend { get; init; }

    /// <summary>Its share of the mix in 32nds.</summary>
    public required int BlendLevel { get; init; }
}
