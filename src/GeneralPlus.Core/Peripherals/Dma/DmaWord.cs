// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Dma;

/// <summary>One word the DMA hardware moved, for diagnostics.</summary>
/// <param name="Channel">The system DMA channel, or <see cref="SpriteCopy"/>.</param>
/// <param name="Source">Word address read, as the DMA addresses memory.</param>
/// <param name="Destination">Word address written, as the DMA addresses memory.</param>
/// <param name="Value">The word written.</param>
/// <param name="Paced">Whether a device took the word when it needed one; otherwise the running instruction started the transfer.</param>
public readonly record struct DmaWord(int Channel, uint Source, uint Destination, ushort Value, bool Paced = false)
{
    /// <summary>The channel of the video unit's copy into sprite RAM (0x7070-0x7072).</summary>
    public const int SpriteCopy = -1;
}
