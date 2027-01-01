// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private readonly HorizontalBlank _horizontalBlank;

    /// <summary>The first time after <paramref name="time"/> at which the PPU stops before its line, or never.</summary>
    private ulong NextHorizontalBlank(ulong time)
    {
        if (!_horizontalBlank.Enabled || _horizontalBlank.Line >= PanelHeight)
        {
            return ulong.MaxValue;
        }
        // The lines share the part of the frame before the vertical blank.
        ulong visible = FrameCycles * 9 / 10;
        ulong stop = (time / FrameCycles * FrameCycles) + (visible * (ulong)_horizontalBlank.Line / (ulong)PanelHeight);
        return stop > time ? stop : stop + FrameCycles;
    }

    private void AdvanceHorizontalBlank(ulong previous)
    {
        if (NextHorizontalBlank(previous) > Cycles)
        {
            return;
        }
        _horizontalBlank.Stop();
        if (_lcd is null)
        {
            Render(_horizontalBlank.DrawnLines, _horizontalBlank.Line);
            _horizontalBlank.KeepDrawnLines(_horizontalBlank.Line);
        }
    }

    /// <summary>The part of the picture that stops have drawn, which the registers no longer describe.</summary>
    /// <remarks>The checkpoint already holds <see cref="Pixels"/>, which has those lines unless the board turns the picture.</remarks>
    private void ArchiveHorizontalBlank(SessionArchive archive, bool stored)
    {
        if (!stored)
        {
            if (archive.Reading)
            {
                _horizontalBlank.DiscardPicture();
            }
            return;
        }
        _horizontalBlank.Archive(archive, PanelHeight);
        bool turned = archive.Boolean(_displayRotation != 0);
        if (archive.Reading && _displayRotation == 0)
        {
            _panel = turned ? new uint[PanelWidth * PanelHeight] : [];
        }
        if (turned)
        {
            archive.Values(_panel.AsSpan(0, _horizontalBlank.DrawnLines * PanelWidth));
        }
    }

    private void Render(int firstLine, int endLine)
    {
        Video.Render(Bus.Memory, Bus.Palette, Bus.Sprites, PanelPixels, PanelWidth, PanelHeight,
            firstLine: firstLine, endLine: endLine);
    }
}
