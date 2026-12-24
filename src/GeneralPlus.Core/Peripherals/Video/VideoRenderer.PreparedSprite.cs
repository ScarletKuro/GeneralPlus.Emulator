// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    /// <summary>
    /// A sprite's screen geometry, palette and tile layout, which depend only
    /// on sprite RAM and the video control registers, not on the scanline.
    /// </summary>
    private struct PreparedSprite
    {
        public uint Tile;
        public int X;
        public int FirstLine;
        public int LastLine;
        public int ScreenWidth;
        public int Mask;
        public int TileWidth;
        public int TileHeight;
        // Zoom in 32nds (32 is full size) and the drawn size it gives.
        public int Zoom;
        public int DrawWidth;
        public int DrawHeight;
        // Rotation level 0-63, clockwise in 5.625 degree steps; 0 draws unrotated.
        public int Angle;
        // How far a rotated sprite reaches beyond its unrotated box on each side.
        public int MarginX;
        public int MarginY;
        // Where a rotated sprite keeps its decoded pixels during the frame.
        public int RotatedSlot;
        public uint PaletteOffset;
        public int BitsPerPixel;
        public int WordsPerRow;
        public int WordsPerTile;
        public byte BlendLevel;
        public bool Blend;
        public bool FlipX;
        public bool FlipY;
    }
}
