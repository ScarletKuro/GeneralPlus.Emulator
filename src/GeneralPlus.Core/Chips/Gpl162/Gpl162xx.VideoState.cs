// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    /// <summary>Copies what the PPU draws from, for diagnostics.</summary>
    /// <remarks>In frame-base mode the screen shows an earlier picture than the registers describe.</remarks>
    public VideoState CaptureVideo()
    {
        return new VideoState(() => new VideoRenderer(_memory) { MemoryAddressMask = _renderer.MemoryAddressMask },
            _memory[..0x10000], [.. _palette], [.. _sprites], ScreenWidth, ScreenHeight, extendedPages: true, [.. _rotationTable]);
    }
}
