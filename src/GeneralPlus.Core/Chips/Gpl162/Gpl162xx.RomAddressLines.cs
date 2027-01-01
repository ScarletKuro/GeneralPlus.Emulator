// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

// A board may connect the bus's address lines to the ROM in another order. The chip never
// notices, because the ROM was written to match, but a dump made from the ROM's own pins has
// the parts those lines select in another order.
public sealed partial class Gpl162xx
{
    // The highest line of the largest ROM the bus reaches without bank pins.
    private const int HighestAddressLine = 23;

    /// <summary>
    /// Exchanges two word address lines between the chip and its ROM, so that external memory
    /// shows the dump as the chip sees it. This is wiring: it is set before firmware runs, and
    /// refused once firmware has moved external RAM into the ROM's window.
    /// </summary>
    /// <param name="first">One line, for example 20 for A20.</param>
    /// <param name="second">The other line.</param>
    public void SwapRomAddressLines(int first, int second)
    {
        if (!CanSwapRomAddressLines(first, second) || !_readOnlyExternal || _image.Length % (4 << Math.Max(first, second)) != 0
            || _romBankPins.Length != 0 || _romBlocks.Length != 0)
        {
            throw new InvalidOperationException("Only two different lines above a ROM's first 64K words, on a board without other ROM wiring, can be exchanged.");
        }
        if (_externalRamStart != _ramBehindRom)
        {
            throw new InvalidOperationException("Address lines are wired before firmware moves the external RAM.");
        }
        int low = 2 << Math.Min(first, second);
        int high = 2 << Math.Max(first, second);
        ReadOnlySpan<byte> source = _image.Span;
        byte[] seen = source.ToArray();
        for (int part = 0; part < seen.Length; part += low)
        {
            if ((part & low) != 0 && (part & high) == 0)
            {
                int other = part ^ low ^ high;
                source.Slice(other, low).CopyTo(seen.AsSpan(part));
                source.Slice(part, low).CopyTo(seen.AsSpan(other));
            }
        }
        _image = seen;
        LoadRom(seen);
        Cpu.InvalidateDecodedBlocks();
    }

    /// <summary>
    /// Whether these are two lines a board can exchange. Lines below A16 also
    /// move the boot vectors, without which a dump is not recognized.
    /// </summary>
    public static bool CanSwapRomAddressLines(int first, int second)
        => first != second && Math.Min(first, second) is >= 16 && Math.Max(first, second) is <= HighestAddressLine;
}
