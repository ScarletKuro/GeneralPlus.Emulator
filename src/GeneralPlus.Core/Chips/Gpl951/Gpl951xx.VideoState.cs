// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    /// <summary>Copies what the PPU draws from, for diagnostics.</summary>
    /// <exception cref="NotSupportedException">The board shows an external LCD, which firmware draws to itself.</exception>
    public VideoState CaptureVideo()
    {
        if (_lcd is not null)
        {
            throw new NotSupportedException("This board shows an external LCD, which firmware draws to itself: the PPU has no picture.");
        }
        return new VideoState(() => new VideoRenderer(Bus) { MemoryAddressMask = Video.MemoryAddressMask },
            [.. Bus.Memory], [.. Bus.Palette], [.. Bus.Sprites], PanelWidth, PanelHeight, extendedPages: false, thirdPageRotation: []);
    }
}
