// SPDX-License-Identifier: GPL-2.0-or-later
// Register names from MAME generalplus_gpl162xx_soc.cpp, BSD-3-Clause, copyright David Haywood.
namespace GeneralPlus.Core.Chips.Gpl162;

// The part of the picture an LCD panel shows. The PPU always draws 320 x 240; the panel
// controller sends the panel a window of it.
public sealed partial class Gpl162xx
{
    private const int ScreenWidth = 320;
    private const int ScreenHeight = 240;
    private const uint PanelControl = 0x7050;
    private const uint PanelLastRow = 0x706d;
    private const uint PanelLastColumn = 0x706f;

    private readonly uint[] _screen = new uint[ScreenWidth * ScreenHeight];

    /// <inheritdoc/>
    public int PixelWidth { get; private set; } = ScreenWidth;

    /// <inheritdoc/>
    public int PixelHeight { get; private set; } = ScreenHeight;

    /// <inheritdoc/>
    public uint[] Pixels { get; private set; }

    /// <summary>
    /// Takes the size of the picture from the window the panel controller sends. Firmware for
    /// 160 x 128 panels sets the end column to 159 and the end row to 128, and for 320 x 240
    /// ones to 320 and 240, so only the row's end lies outside. The window starts at 0 in all of it.
    /// </summary>
    private void FollowPanel()
    {
        bool windowed = (_memory[PanelControl] & 1) != 0 && _memory[PanelLastRow] != 0 && _memory[PanelLastColumn] != 0;
        int width = windowed ? Math.Min(_memory[PanelLastColumn] + 1, ScreenWidth) : ScreenWidth;
        int height = windowed ? Math.Min((int)_memory[PanelLastRow], ScreenHeight) : ScreenHeight;
        if (width == PixelWidth && height == PixelHeight)
        {
            return;
        }
        PixelWidth = width;
        PixelHeight = height;
        Pixels = width == ScreenWidth && height == ScreenHeight ? _screen : new uint[width * height];
    }

    /// <summary>Copies the panel's window out of the whole picture.</summary>
    private void ShowPanel()
    {
        if (Pixels == _screen)
        {
            return;
        }
        for (int row = 0; row < PixelHeight; row++)
        {
            _screen.AsSpan(row * ScreenWidth, PixelWidth).CopyTo(Pixels.AsSpan(row * PixelWidth));
        }
    }
}
