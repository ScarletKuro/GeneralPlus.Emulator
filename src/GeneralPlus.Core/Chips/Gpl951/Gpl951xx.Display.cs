// SPDX-License-Identifier: BSD-3-Clause
// I80 interface behavior from MAME generalplus_gpl951xx_soc.cpp, copyright David Haywood.
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private I80LcdController? _lcd;
    private int _displayRotation;

    // The panel's own picture when it is mounted turned, before it is turned into Pixels.
    private uint[] _panel = [];

    /// <summary>Width of the picture in <see cref="Pixels"/>, as the player sees it.</summary>
    public int PixelWidth { get; private set; } = 128;

    /// <summary>Height of the picture in <see cref="Pixels"/>, as the player sees it.</summary>
    public int PixelHeight { get; private set; } = 128;

    /// <summary>Width the display controller scans, before <see cref="DisplayRotation"/>.</summary>
    public int PanelWidth { get; private set; } = 128;

    /// <summary>Height the display controller scans, before <see cref="DisplayRotation"/>.</summary>
    public int PanelHeight { get; private set; } = 128;

    /// <summary>
    /// How far the board turns the panel's picture clockwise, in degrees (0, 90, 180 or
    /// 270): a device whose panel is mounted on its side scans landscape lines that the
    /// player sees upright. <see cref="Pixels"/> holds the turned picture.
    /// Turning keeps the picture's words: a checkpoint restored before the board is
    /// configured already holds the picture as that board presents it (checkpoints
    /// belong to one board, its turn included), and reset clears the picture.
    /// </summary>
    public int DisplayRotation
    {
        get => _displayRotation;
        set
        {
            if (value is not (0 or 90 or 180 or 270))
            {
                throw new ArgumentOutOfRangeException(nameof(value), "The display turns by 0, 90, 180 or 270 degrees.");
            }
            if (_displayRotation != value)
            {
                _displayRotation = value;
                bool sideways = value is 90 or 270;
                PixelWidth = sideways ? PanelHeight : PanelWidth;
                PixelHeight = sideways ? PanelWidth : PanelHeight;
                int pixels = value == 0 ? 0 : PanelWidth * PanelHeight;
                // A checkpoint restored before the board is configured may have brought the panel's lines.
                if (_panel.Length != pixels)
                {
                    _panel = new uint[pixels];
                }
            }
        }
    }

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

    /// <summary>
    /// Use the internal PPU display, removing any external LCD. Its size is machine state,
    /// not board wiring: it stays as it is (as a restored checkpoint or the game's TFT
    /// controller set it) until the game programs the controller.
    /// </summary>
    public void UseInternalDisplay()
    {
        _lcd = null;
    }

    private void Resize(int width, int height)
    {
        if (PanelWidth != width || PanelHeight != height)
        {
            Allocate(width, height);
        }
    }

    private void Allocate(int width, int height)
    {
        PanelWidth = width;
        PanelHeight = height;
        _horizontalBlank.DiscardPicture();
        bool sideways = _displayRotation is 90 or 270;
        PixelWidth = sideways ? height : width;
        PixelHeight = sideways ? width : height;
        Pixels = new uint[width * height];
        Array.Fill(Pixels, 0xff000000u);
        _panel = _displayRotation == 0 ? [] : new uint[width * height];
    }

    // The buffer the display controller fills: Pixels itself unless the picture turns.
    private uint[] PanelPixels => _displayRotation == 0 ? Pixels : _panel;

    // Turn the panel's picture clockwise into Pixels.
    private void RotatePanel()
    {
        int width = PanelWidth;
        int height = PanelHeight;
        uint[] source = _panel;
        uint[] target = Pixels;
        for (int y = 0; y < height; y++)
        {
            int row = y * width;
            for (int x = 0; x < width; x++)
            {
                int destination = _displayRotation switch
                {
                    90 => (x * height) + (height - 1 - y),
                    180 => ((height - 1 - y) * width) + (width - 1 - x),
                    _ => ((width - 1 - x) * height) + y,
                };
                target[destination] = source[row + x];
            }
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
