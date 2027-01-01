// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// The video interrupt at a position of the TV picture, so that firmware can change what
/// the lines below it show. Registers, flag and the first visible line follow MAME.
/// </summary>
/// <remarks>
/// Firmware that scrolls a page past its lower edge confirms the lines: it sets the line 18 below the
/// one that shows the top of the page, at pixel 288, and selects the other half of the page there.
/// </remarks>
public sealed partial class Gpl162xx
{
    private const uint PositionX = 0x7036;
    private const uint PositionY = 0x7037;
    // The SPG290's guide gives its two positions this range. MAME keeps nine bits, but firmware also writes 800.
    private const ushort PositionMask = 0x03ff;
    private const ushort PositionFlag = 0x0002;
    private const int FirstVisiblePosition = 19;

    // An NTSC line at the 6.75 MHz pixel clock of a 320-pixel picture.
    private const int LinePixels = 429;

    private void MapPositionInterrupt(RegisterMap map)
    {
        const RegisterTiming timing = RegisterTiming.WriteCompletesElapsedTime | RegisterTiming.WriteMovesEdges;
        map.Declare(PositionX, PositionY, timing);
        map.Declare(VideoInterruptEnable, VideoInterruptEnable, timing);
    }

    /// <summary>The line of the field, from the start of the blank, that holds the position.</summary>
    private int PositionLine()
        => ((_memory[PositionY] & PositionMask) + BlankLines - FirstVisiblePosition) % FieldLines;

    /// <summary>The next time the picture reaches the position, or never.</summary>
    private long NextPositionHit()
    {
        int x = _memory[PositionX] & PositionMask;
        if ((_memory[VideoInterruptEnable] & PositionFlag) == 0
            || x >= LinePixels
            || (_memory[PositionY] & PositionMask) >= FieldLines)
        {
            return long.MaxValue;
        }
        long pixel = ((long)PositionLine() * LinePixels) + x;
        long hit = (_horizontalBlankTime / FramePeriod * FramePeriod)
            + (FramePeriod * pixel / (FieldLines * LinePixels));
        return hit > _horizontalBlankTime ? hit : hit + FramePeriod;
    }

    /// <summary>The line of the position keeps the registers it started with.</summary>
    private void HitPosition()
    {
        _horizontalBlank.Raise(PositionFlag);
        DrawLinesAbove(PositionLine() - BlankLines + 1);
    }
}
