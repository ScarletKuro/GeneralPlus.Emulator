// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>A tile of a background page, for diagnostics.</summary>
/// <param name="Column">Column in the tile map.</param>
/// <param name="Row">Row in the tile map.</param>
/// <param name="Number">Tile number.</param>
/// <param name="MapAddress">Word address of its map entry.</param>
/// <param name="GraphicsAddress">Word address of its graphics.</param>
/// <param name="PaletteOffset">Its first palette entry.</param>
/// <param name="FlipX">Whether it is mirrored left to right.</param>
/// <param name="FlipY">Whether it is mirrored top to bottom.</param>
/// <param name="Blend">Whether it mixes with what lies below.</param>
public sealed record VideoTile(int Column, int Row, uint Number, uint MapAddress, uint GraphicsAddress, int PaletteOffset,
    bool FlipX, bool FlipY, bool Blend);
