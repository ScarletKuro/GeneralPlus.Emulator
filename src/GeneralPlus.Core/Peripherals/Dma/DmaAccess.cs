// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Dma;

/// <summary>One read or write the DMA hardware made, for diagnostics.</summary>
/// <remarks>Transfers that pack or split words read or write twice, so both ends keep the values they really held.</remarks>
/// <param name="Channel">The system DMA channel, or <see cref="SpriteCopy"/>.</param>
/// <param name="Address">Word address accessed, as the DMA addresses memory.</param>
/// <param name="Value">The word read or written there.</param>
/// <param name="Write">Whether this is the write; otherwise the read.</param>
/// <param name="OtherAddress">The other end of the transfer at that moment.</param>
/// <param name="Paced">Whether a device took the word when it needed one; otherwise the running instruction started the transfer.</param>
public readonly record struct DmaAccess(int Channel, uint Address, ushort Value, bool Write, uint OtherAddress, bool Paced = false)
{
    /// <summary>The channel of the video unit's copy into sprite RAM (0x7070-0x7072).</summary>
    public const int SpriteCopy = -1;
}
