// SPDX-License-Identifier: BSD-3-Clause
// Adapted from MAME unknown_bftetris_lcdc.cpp, copyright David Haywood.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Video;

/// <summary>
/// External RGB565 LCD controller with its own frame memory, fed by the CPU
/// through the SoC's I80 interface on boards that bypass the PPU output.
/// The panel is wired to 16 or 8 data lines: on an 8-bit bus it reads the low
/// byte of each transfer, and a pixel takes two transfers, high byte first.
/// </summary>
/// <param name="busWidth">Data lines the panel is wired to: 16 or 8.</param>
public sealed class I80LcdController(int busWidth = 16)
{
    private readonly ushort[] _memory = new ushort[512 * 256];
    private bool _pendingHighByte;
    private byte _highByte;
    private ushort _command;
    private int _parameter;
    private int _minimumX;
    private int _maximumX;
    private int _minimumY;
    private int _maximumY;
    private int _x;
    private int _y;
    private bool _displayOn;
    private bool _sleeping = true;

    /// <summary>Data lines the panel is wired to: 16, or 8 for two transfers per pixel.</summary>
    public int BusWidth { get; private set; } = busWidth is 8 or 16
        ? busWidth
        : throw new ArgumentOutOfRangeException(nameof(busWidth), "The LCD bus is 8 or 16 bits wide.");

    /// <summary>
    /// Latches a command strobe: sleep in/out (0x10/0x11), display off/on
    /// (0x28/0x29), column/row window (0x2a/0x2b) or memory write (0x2c).
    /// </summary>
    /// <param name="command">Command word from the I80 data latch.</param>
    public void WriteCommand(ushort command)
    {
        _command = command;
        _parameter = 0;
        // A command ends a memory write; half a pixel is discarded.
        _pendingHighByte = false;
        switch (command)
        {
            case 0x10:
                _sleeping = true;
                break;
            case 0x11:
                _sleeping = false;
                break;
            case 0x28:
                _displayOn = false;
                break;
            case 0x29:
                _displayOn = true;
                break;
            case 0x2c:
                _x = _minimumX;
                _y = _minimumY;
                break;
        }
    }

    /// <summary>
    /// Latches a data strobe for the current command: a window coordinate byte,
    /// or an RGB565 pixel stored at the write cursor, which advances and wraps
    /// within the window.
    /// </summary>
    /// <param name="data">Data word from the I80 data latch.</param>
    public void WriteData(ushort data)
    {
        if (_command is 0x2a or 0x2b && _parameter < 4)
        {
            ref int minimum = ref (_command == 0x2a ? ref _minimumX : ref _minimumY);
            ref int maximum = ref (_command == 0x2a ? ref _maximumX : ref _maximumY);
            int value = data & 255;
            switch (_parameter)
            {
                case 0:
                    minimum = (minimum & 255) | (value << 8);
                    break;
                case 1:
                    minimum = (minimum & 0xff00) | value;
                    break;
                case 2:
                    maximum = (maximum & 255) | (value << 8);
                    break;
                case 3:
                    maximum = (maximum & 0xff00) | value;
                    _x = _minimumX;
                    _y = _minimumY;
                    break;
            }
        }
        else if (_command == 0x2c)
        {
            if (BusWidth == 8)
            {
                if (!_pendingHighByte)
                {
                    _highByte = (byte)data;
                    _pendingHighByte = true;
                    _parameter = Math.Min(_parameter + 1, 65536);
                    return;
                }
                data = (ushort)((_highByte << 8) | (byte)data);
                _pendingHighByte = false;
            }
            _memory[(_x + _y * 512) & 0x1ffff] = data;
            _x++;
            if (_x > _maximumX)
            {
                _x = _minimumX;
                _y++;
                if (_y > _maximumY)
                {
                    _y = _minimumY;
                }
            }
        }
        _parameter = Math.Min(_parameter + 1, 65536);
    }

    /// <summary>
    /// Converts the top-left area of frame memory to opaque ARGB pixels; the
    /// frame is black while the panel sleeps or the display is off.
    /// </summary>
    /// <param name="pixels">Destination of <paramref name="width"/> by <paramref name="height"/> pixels.</param>
    /// <param name="width">Visible columns, at most 512.</param>
    /// <param name="height">Visible rows, at most 256.</param>
    public void Render(Span<uint> pixels, int width, int height)
    {
        pixels.Fill(0xff000000u);
        if (!_displayOn || _sleeping)
        {
            return;
        }
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                ushort color = _memory[y * 512 + x];
                uint red = (uint)((color >> 11) & 31);
                uint green = (uint)((color >> 5) & 63);
                uint blue = (uint)(color & 31);
                pixels[y * width + x] = 0xff000000u | (((red << 3) | (red >> 2)) << 16)
                    | (((green << 2) | (green >> 4)) << 8) | ((blue << 3) | (blue >> 2));
            }
        }
    }

    /// <summary>
    /// Restores from a checkpoint older than version 7, which has no bus state:
    /// the configured width stays and no pixel is half sent.
    /// </summary>
    internal void ResetBus()
    {
        _pendingHighByte = false;
        _highByte = 0;
    }

    /// <summary>
    /// The bus width and a pixel's pending high byte, appended in checkpoint
    /// version 7; see <see cref="ResetBus"/> for older checkpoints.
    /// </summary>
    internal void ArchiveBus(SessionArchive archive)
    {
        int width = archive.I32(BusWidth);
        if (width is not (8 or 16))
        {
            throw new InvalidDataException("Invalid LCD bus width.");
        }
        BusWidth = width;
        _pendingHighByte = archive.Boolean(_pendingHighByte);
        _highByte = archive.U8(_highByte);
    }

    internal void Archive(SessionArchive archive)
    {
        archive.Values(_memory);
        _command = archive.U16(_command);
        _parameter = archive.I32(_parameter);
        _minimumX = archive.I32(_minimumX);
        _maximumX = archive.I32(_maximumX);
        _minimumY = archive.I32(_minimumY);
        _maximumY = archive.I32(_maximumY);
        _x = archive.I32(_x);
        _y = archive.I32(_y);
        _displayOn = archive.Boolean(_displayOn);
        _sleeping = archive.Boolean(_sleeping);
        if (_parameter is < 0 or > 65536 || _minimumX is < 0 or > 65535 || _maximumX is < 0 or > 65535
            || _minimumY is < 0 or > 65535 || _maximumY is < 0 or > 65535
            || _x is < 0 or > 65535 || _y is < 0 or > 65535)
        {
            throw new InvalidDataException("Invalid LCD controller state.");
        }
        if (_parameter is < 0 or > 65536
            || new[] { _minimumX, _maximumX, _minimumY, _maximumY, _x, _y }.Any(value => value is < 0 or > 65536))
        {
            throw new InvalidDataException("Invalid LCD controller state.");
        }
    }
}
