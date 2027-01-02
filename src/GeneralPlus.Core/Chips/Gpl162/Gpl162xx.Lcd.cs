// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Chips.Gpl162;

// An LCD controller on the external bus, on boards whose program draws the picture itself.
public sealed partial class Gpl162xx
{
    // The line that tells the controller's index from its data: firmware uses 200000h and 20FC00h.
    private const uint LcdDataLine = 0x8000;

    private IndexedLcdController? _lcd;

    /// <summary>
    /// Puts an LCD controller on the external bus, in the place of any memory, whose picture
    /// takes the place of the PPU's. The program then runs from internal RAM.
    /// </summary>
    /// <param name="flipped">Whether the panel shows the picture's lines in the opposite order.</param>
    /// <exception cref="InvalidOperationException">The board starts from a parallel ROM on that bus.</exception>
    public void ConnectLcd(bool flipped = false)
    {
        if (_readOnlyExternal)
        {
            throw new InvalidOperationException("The board has a ROM on the bus of the LCD controller.");
        }
        SetExternalWords(0);
        Cpu.DecodeAllRam();
        _lcd = new IndexedLcdController(flipped);
        PixelWidth = IndexedLcdController.PanelHeight;
        PixelHeight = IndexedLcdController.PanelWidth;
        Pixels = new uint[PixelWidth * PixelHeight];
        Array.Fill(Pixels, 0xff000000u);
    }

    private static void WriteLcd(IndexedLcdController lcd, uint address, ushort value)
    {
        if ((address & LcdDataLine) == 0)
        {
            lcd.WriteIndex((byte)value);
        }
        else
        {
            lcd.WriteData((byte)value);
        }
    }

    private void ShowLcd(IndexedLcdController lcd) => lcd.Render(Pixels);
}
