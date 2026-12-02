// SPDX-License-Identifier: BSD-3-Clause
// I80 interface behavior from MAME generalplus_gpl951xx_soc.cpp, copyright David Haywood.
using GeneralPlus.Core.Video;

namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private I80LcdController? _lcd;

    public int PixelWidth { get; private set; } = 128;
    public int PixelHeight { get; private set; } = 128;
    public bool UsesExternalLcd => _lcd is not null;

    public void ConfigureDisplay(int width, int height, bool externalLcd = false)
    {
        if (width is < 1 or > 640 || height is < 1 or > 480
            || (externalLcd && (width > 512 || height > 256)))
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Unsupported display dimensions.");
        }
        if (PixelWidth != width || PixelHeight != height)
        {
            PixelWidth = width;
            PixelHeight = height;
            Pixels = new uint[width * height];
            Array.Fill(Pixels, 0xff000000u);
        }
        if (externalLcd)
        {
            _lcd ??= new I80LcdController();
        }
        else
        {
            _lcd = null;
        }
    }

    private void WriteDisplayControl(ushort control)
    {
        if (_lcd is null || (control & 1) == 0)
        {
            return;
        }
        int mode = (control >> 4) & 15;
        if (mode == 8)
        {
            _lcd.WriteCommand(_memory[0x705b]);
        }
        else if (mode == 10)
        {
            _lcd.WriteData(_memory[0x705b]);
        }
    }

    /// <summary>
    /// I80 LCD interface: control and strobe at 0x7050, status at 0x705a and
    /// the data latch at 0x705b, which holds the written word.
    /// </summary>
    private void MapDisplayRegisters(RegisterMap map)
    {
        map.MapWrite(0x7050, (_, _, value) => WriteDisplayControl(value));
        map.MapRead(0x705a, _ => InVerticalBlank ? (ushort)0x12 : (ushort)0);
    }
}
