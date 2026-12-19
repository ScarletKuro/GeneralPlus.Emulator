// SPDX-License-Identifier: BSD-3-Clause
// I80 interface behavior from MAME generalplus_gpl951xx_soc.cpp, copyright David Haywood.
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.Video;

namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private I80LcdController? _lcd;

    /// <summary>Width of the board's display and of <see cref="Pixels"/>, in pixels.</summary>
    public int PixelWidth { get; private set; } = 128;

    /// <summary>Height of the board's display and of <see cref="Pixels"/>, in pixels.</summary>
    public int PixelHeight { get; private set; } = 128;

    /// <summary>Whether frames come from an external LCD driven over the I80 interface instead of the internal PPU.</summary>
    public bool UsesExternalLcd => _lcd is not null;

    /// <summary>Data lines the external LCD is wired to (16 or 8), or 0 without one.</summary>
    public int LcdBusWidth => _lcd?.BusWidth ?? 0;

    /// <summary>
    /// Set the board's display size and whether it is an external I80 LCD;
    /// a size change reallocates <see cref="Pixels"/> as black. An external LCD keeps
    /// this size; the internal display keeps it only until the game programs its TFT
    /// controller, which then sets the size.
    /// </summary>
    /// <param name="width">Display width: 1-640, or at most 512 for an external LCD.</param>
    /// <param name="height">Display height: 1-480, or at most 256 for an external LCD.</param>
    /// <param name="externalLcd">True to attach an I80 LCD controller, keeping an existing one of the same bus width; false to remove it.</param>
    /// <param name="lcdBusWidth">Data lines the external LCD is wired to: 16, or 8 for two transfers per pixel.</param>
    public void ConfigureDisplay(int width, int height, bool externalLcd = false, int lcdBusWidth = 16)
    {
        if (width is < 1 or > 640 || height is < 1 or > 480
            || (externalLcd && (width > 512 || height > 256)))
        {
            throw new ArgumentOutOfRangeException(nameof(width), "Unsupported display dimensions.");
        }
        if (lcdBusWidth is not (8 or 16))
        {
            throw new ArgumentOutOfRangeException(nameof(lcdBusWidth), "The LCD bus is 8 or 16 bits wide.");
        }
        Resize(width, height);
        if (externalLcd)
        {
            if (_lcd is null || _lcd.BusWidth != lcdBusWidth)
            {
                _lcd = new I80LcdController(lcdBusWidth);
            }
        }
        else
        {
            _lcd = null;
        }
    }

    private void Resize(int width, int height)
    {
        if (PixelWidth != width || PixelHeight != height)
        {
            PixelWidth = width;
            PixelHeight = height;
            Pixels = new uint[width * height];
            Array.Fill(Pixels, 0xff000000u);
        }
    }

    /// <summary>
    /// Take the internal display's size from the TFT controller, as the panel shows what
    /// the controller scans: P_TFT_V_Width (0x7051) and P_TFT_H_Width (0x7055) hold the
    /// lines and columns less one (the vendor driver writes 128 - 1 for a 128-pixel
    /// panel), narrowed to the PPU's free-size output (P_PPU_Free_Height and _Width,
    /// 0x70db and 0x70dc) when the game sets it: one game scans 129 columns of a
    /// 128-pixel picture. Until the game programs the controller, the configured size stays.
    /// </summary>
    private void FollowDisplayController()
    {
        ushort[] memory = Bus.Memory;
        int lines = memory[0x7051];
        int columns = memory[0x7055];
        if (lines == 0 || columns == 0)
        {
            return;
        }
        int height = Math.Min(lines + 1, 480);
        int width = Math.Min(columns + 1, 640);
        if (memory[0x70db] != 0)
        {
            height = Math.Min(height, memory[0x70db]);
        }
        if (memory[0x70dc] != 0)
        {
            width = Math.Min(width, memory[0x70dc]);
        }
        Resize(width, height);
    }

    private void WriteDisplayControl(ushort control, ushort latch)
    {
        if (_lcd is null || (control & 1) == 0)
        {
            return;
        }
        int mode = (control >> 4) & 15;
        if (mode == 8)
        {
            _lcd.WriteCommand(latch);
        }
        else if (mode == 10)
        {
            _lcd.WriteData(latch);
        }
    }

    /// <summary>
    /// I80 LCD interface: control and strobe at 0x7050, status at 0x705a and
    /// the data latch at 0x705b, which holds the written word.
    /// </summary>
    private void MapDisplayRegisters(RegisterMap map)
    {
        // The strobe commits the latch to the controller, whose state only
        // rendering, checkpoints and diagnostics read.
        map.MapQueuedWrite(0x7050, 0x705b, writes =>
        {
            foreach (ref readonly QueuedWrite write in writes)
            {
                WriteDisplayControl(write.Value, write.Captured);
            }
        });
        map.MapRead(0x705a, _ => InVerticalBlank ? (ushort)0x12 : (ushort)0);
    }
}
