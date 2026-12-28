// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    /// <summary>A point on the edge of a stretched sprite, in 65536ths of a pixel of the screen and of the sprite's picture.</summary>
    private struct EdgePoint
    {
        public int X;
        public int Column;
        public int Row;
    }
}
