// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Diagnostics.Video;

/// <summary>A page or sprite that has a pixel at a place of the screen.</summary>
/// <param name="Page">The page, or null for a sprite.</param>
/// <param name="Tile">The page's tile there, or null for a bitmap or sprite.</param>
/// <param name="Sprite">The sprite, or null for a page.</param>
/// <param name="PaletteIndex">The palette entry the pixel selects, or null for a bitmap that holds colours.</param>
/// <param name="Color">Its RGB555 colour, before blending and fading.</param>
/// <param name="Blend">Whether it mixes with what lies below.</param>
/// <param name="Visible">Whether nothing opaque lies above it.</param>
public sealed record VideoSource(VideoPage? Page, VideoTile? Tile, VideoSprite? Sprite, int? PaletteIndex, ushort Color, bool Blend,
    bool Visible);
