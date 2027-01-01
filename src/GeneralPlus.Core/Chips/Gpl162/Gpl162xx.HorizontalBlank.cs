// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

public sealed partial class Gpl162xx
{
    // An NTSC field: the vertical blank that starts it, then the 240 visible lines.
    private const int FieldLines = 262;
    private const int BlankLines = 22;

    private const long BlankPeriod = (long)FramePeriod * BlankLines / FieldLines;

    private const uint LineCounter = 0x7038;

    /// <summary>
    /// The line of the field, from the start of the blank. An interlaced picture counts on through
    /// its second field: firmware tells its two blank interrupts apart by that.
    /// </summary>
    private ushort CurrentLine()
    {
        // A line starts at the last whole cycle at or before its time, as the horizontal stop does.
        long elapsed = Cpu.PendingCycles % FramePeriod;
        long line = (((elapsed + 1) * FieldLines) - 1) / FramePeriod;
        bool interlaced = (_memory[VideoControl] & PictureScan) == VgaPicture;
        bool secondField = ((Cpu.PendingCycles / FramePeriod) & 1) != 0;
        return (ushort)(interlaced && secondField ? line + FieldLines : line);
    }

    private readonly HorizontalBlank _horizontalBlank;

    // Stops up to this time have been handled.
    private long _horizontalBlankTime;

    /// <summary>The next time the PPU stops before its line, or never.</summary>
    private long NextHorizontalBlank()
    {
        if (!_horizontalBlank.Enabled || _horizontalBlank.Line >= ScreenHeight)
        {
            return long.MaxValue;
        }
        long stop = (_horizontalBlankTime / FramePeriod * FramePeriod)
            + ((long)FramePeriod * (BlankLines + _horizontalBlank.Line) / FieldLines);
        return stop > _horizontalBlankTime ? stop : stop + FramePeriod;
    }

    private void AdvanceHorizontalBlank()
    {
        bool stopped = !Sleeping && NextHorizontalBlank() <= Cpu.PendingCycles;
        bool positionHit = !Sleeping && NextPositionHit() <= Cpu.PendingCycles;
        _horizontalBlankTime = Cpu.PendingCycles;
        if (stopped)
        {
            _horizontalBlank.Stop();
            DrawLinesAbove(_horizontalBlank.Line);
        }
        if (positionHit)
        {
            HitPosition();
        }
    }

    /// <summary>Draws the lines above <paramref name="line"/> that an earlier interrupt has not, with the registers of this moment.</summary>
    private void DrawLinesAbove(int line)
    {
        if (!DrawsIntoBuffer && line > _horizontalBlank.DrawnLines)
        {
            Render(Screen, ScreenWidth, ScreenHeight, _horizontalBlank.DrawnLines, line);
            _horizontalBlank.KeepDrawnLines(line);
        }
    }

    /// <summary>The part of the picture that stops have drawn, which the registers no longer describe.</summary>
    private void ArchiveHorizontalBlank(SessionArchive archive, bool stored)
    {
        if (stored)
        {
            _horizontalBlank.Archive(archive, ScreenHeight);
            _horizontalBlankTime = archive.I64(_horizontalBlankTime);
            if (_horizontalBlank.DrawnLines > 0)
            {
                // Otherwise the screen may still have another size, and a checkpoint must not change it.
                archive.Values(Screen.AsSpan(0, _horizontalBlank.DrawnLines * ScreenWidth));
            }
        }
        else if (archive.Reading)
        {
            _horizontalBlank.DiscardPicture();
            _horizontalBlankTime = Cpu.PendingCycles;
        }
    }
}
