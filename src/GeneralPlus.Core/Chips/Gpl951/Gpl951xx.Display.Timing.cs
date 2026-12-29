// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    // Panel timing remains the existing 30 Hz, with a final 10% blank interval.
    // GPIO sync, TFT status and video IRQs share these edges. Register-derived
    // pixel clocks/porches require additional chip-specific documentation.
    private bool InVerticalBlank => Cycles % FrameCycles >= FrameCycles * 9 / 10;

    /// <summary>The master tick of the next vertical blank start or end.</summary>
    private ulong NextDisplayEdge()
    {
        ulong frame = Cycles / FrameCycles * FrameCycles;
        ulong blank = frame + (FrameCycles * 9 / 10);
        return Cycles < blank ? blank : frame + FrameCycles;
    }

    private void AdvanceDisplayTiming(ulong previous)
    {
        ulong frame = previous / FrameCycles * FrameCycles;
        ulong next = frame + (FrameCycles * 9 / 10);
        bool entering = previous < next;
        if (!entering)
        {
            next = frame + FrameCycles;
        }
        while (next <= Cycles)
        {
            if (entering)
            {
                if ((_memory[0x7062] & 1) != 0)
                {
                    _memory[0x7063] |= 0x801;
                }
                next += FrameCycles / 10;
            }
            else
            {
                _memory[0x7063] &= 0xfffe;
                next += FrameCycles * 9 / 10;
            }
            entering = !entering;
        }
    }
}
