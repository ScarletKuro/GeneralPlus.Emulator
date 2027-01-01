// SPDX-License-Identifier: GPL-2.0-or-later
// Register names from MAME generalplus_gpl162xx_soc.cpp, BSD-3-Clause, copyright David Haywood.
namespace GeneralPlus.Core.Chips.Gpl162;

// The size of the picture. The PPU draws 320 x 240, or 640 x 480 in VGA mode; the panel
// controller sends an LCD panel a window of it.
public sealed partial class Gpl162xx
{
    private const int SmallWidth = 320;
    private const int SmallHeight = 240;
    private const ushort VgaPicture = 0x0010;
    private const uint PanelControl = 0x7050;
    private const uint PanelLastRow = 0x706d;
    private const uint PanelLastColumn = 0x706f;

    private uint[] _screen = new uint[SmallWidth * SmallHeight];

    private int PictureScale => (_memory[VideoControl] & VgaPicture) != 0 ? 2 : 1;

    private int ScreenWidth => SmallWidth * PictureScale;

    private int ScreenHeight => SmallHeight * PictureScale;

    /// <summary>The whole picture, black after the PPU changed its size.</summary>
    private uint[] Screen
    {
        get
        {
            int size = ScreenWidth * ScreenHeight;
            if (_screen.Length != size)
            {
                _screen = new uint[size];
                Array.Fill(_screen, 0xff000000u);
            }
            return _screen;
        }
    }

    /// <inheritdoc/>
    public int PixelWidth { get; private set; } = SmallWidth;

    /// <inheritdoc/>
    public int PixelHeight { get; private set; } = SmallHeight;

    /// <inheritdoc/>
    public uint[] Pixels { get; private set; }

    /// <summary>
    /// Takes the size of the picture from the window the panel controller sends. Firmware for
    /// 160 x 128 panels sets the end column to 159 and the end row to 128, and for 320 x 240
    /// ones to 320 and 240, so only the row's end lies outside. The window starts at 0 in all of it.
    /// </summary>
    private void FollowPanel()
    {
        if (_lcd is not null)
        {
            return;
        }
        bool windowed = (_memory[PanelControl] & 1) != 0 && _memory[PanelLastRow] != 0 && _memory[PanelLastColumn] != 0;
        int width = windowed ? Math.Min(_memory[PanelLastColumn] + 1, ScreenWidth) : ScreenWidth;
        int height = windowed ? Math.Min(_memory[PanelLastRow], ScreenHeight) : ScreenHeight;
        uint[] screen = Screen;
        bool whole = width == ScreenWidth && height == ScreenHeight;
        if (width == PixelWidth && height == PixelHeight && whole == (Pixels == screen))
        {
            return;
        }
        PixelWidth = width;
        PixelHeight = height;
        Pixels = whole ? screen : new uint[width * height];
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
