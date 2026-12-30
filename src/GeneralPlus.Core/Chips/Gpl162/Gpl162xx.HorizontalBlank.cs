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

    // Line zero begins at the end of blank. Round the same way as the horizontal stop,
    // which falls on the last whole cycle at or before the start of a line.
    private ushort CurrentLine()
    {
        long elapsed = Cpu.PendingCycles % FramePeriod;
        long line = (((elapsed + 1) * FieldLines) - 1) / FramePeriod;
        return (ushort)((line + FieldLines - BlankLines) % FieldLines);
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
        _horizontalBlankTime = Cpu.PendingCycles;
        if (!stopped)
        {
            return;
        }
        _horizontalBlank.Stop();
        if ((_memory[VideoControl] & FrameBase) == 0)
        {
            Render(Screen, ScreenWidth, ScreenHeight, _horizontalBlank.DrawnLines, _horizontalBlank.Line);
            _horizontalBlank.KeepDrawnLines();
        }
    }

    /// <summary>The part of the picture that stops have drawn, which the registers no longer describe.</summary>
    private void ArchiveHorizontalBlank(SessionArchive archive, bool stored)
    {
        if (stored)
        {
            _horizontalBlank.Archive(archive, ScreenHeight);
            _horizontalBlankTime = archive.I64(_horizontalBlankTime);
            archive.Values(Screen.AsSpan(0, _horizontalBlank.DrawnLines * ScreenWidth));
        }
        else if (archive.Reading)
        {
            _horizontalBlank.DiscardPicture();
            _horizontalBlankTime = Cpu.PendingCycles;
        }
    }
}
