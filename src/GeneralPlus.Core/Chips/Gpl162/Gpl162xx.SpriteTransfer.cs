// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    private const uint SpriteWindow = 0x7400;
    private const uint SpriteWindowWords = 0x400;

    /// <summary>
    /// Copies words within the window of sprite RAM in one step, with the outcome of copying them one
    /// by one. Programs that compose their picture there move tens of thousands per frame.
    /// </summary>
    /// <returns>False for any other transfer, and while something observes the accesses.</returns>
    private bool TryCopySprites(ushort mode, DmaBlock block)
    {
        if ((mode & TransferForms) != 0 || _accessObserver is not null || _dma.Accessed is not null
            || !InSpriteWindow(block.Source, block.Length) || !InSpriteWindow(block.Destination, block.Length))
        {
            return false;
        }
        Span<ushort> source = _sprites.AsSpan((int)SpriteIndex(block.Source));
        Span<ushort> destination = _sprites.AsSpan((int)SpriteIndex(block.Destination), (int)block.Length);
        // Words copied onto later words of the source are copied again: what lies between the two
        // addresses repeats, and each round can copy all that is there already.
        int distance = block.Destination > block.Source ? (int)(block.Destination - block.Source) : destination.Length;
        int copied = 0;
        while (copied < destination.Length)
        {
            int count = Math.Min(distance + copied, destination.Length - copied);
            source.Slice(0, count).CopyTo(destination[copied..]);
            copied += count;
        }
        return true;
    }

    private static bool InSpriteWindow(uint start, uint words)
        => start >= SpriteWindow && start < SpriteWindow + SpriteWindowWords && words <= SpriteWindow + SpriteWindowWords - start;
}
