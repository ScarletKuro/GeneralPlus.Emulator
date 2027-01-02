// SPDX-License-Identifier: GPL-2.0-or-later
// Register behaviour from the ILI9325 data sheet.
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// An LCD controller of the ILI932x kind with a 240 x 320 panel, on an 8-bit bus. An index
/// selects one of its 16-bit registers, and register 22h passes pixels into its memory.
/// Both take two transfers, the high byte first.
/// </summary>
public sealed class IndexedLcdController
{
    /// <summary>Pixels of a panel row, which the controller calls horizontal.</summary>
    public const int PanelWidth = 240;

    /// <summary>Rows of the panel, which the controller calls vertical.</summary>
    public const int PanelHeight = 320;

    private const int EntryMode = 0x03;
    private const int DisplayControl = 0x07;
    private const int HorizontalAddress = 0x20;
    private const int VerticalAddress = 0x21;
    private const int MemoryData = 0x22;
    private const int WindowLeft = 0x50;
    private const int WindowRight = 0x51;
    private const int WindowTop = 0x52;
    private const int WindowBottom = 0x53;
    private const int RegisterCount = 0x100;

    // Address bits the controller has; programs leave others set.
    private const int HorizontalMask = 0x00ff;
    private const int VerticalMask = 0x01ff;

    private const int VerticalFirst = 0x0008;
    private const int HorizontalForward = 0x0010;
    private const int VerticalForward = 0x0020;
    // Shows the picture in memory. The two lowest bits switch the outputs only on some controllers
    // of this kind: the program of a board with another one leaves them clear.
    private const int ShowPicture = 0x0100;

    private readonly ushort[] _memory = new ushort[PanelWidth * PanelHeight];
    private readonly ushort[] _registers = new ushort[RegisterCount];
    private byte _index;
    private byte _highByte;
    private bool _hasHighByte;
    private bool _hasHighIndex;
    private int _horizontal;
    private int _vertical;

    private readonly bool _flipped;

    /// <summary>A controller after power-up, which shows nothing.</summary>
    /// <param name="flipped">Whether its panel shows the picture's lines in the opposite order.</param>
    public IndexedLcdController(bool flipped = false)
    {
        _flipped = flipped;
        Reset();
    }

    /// <summary>One transfer of the index, whose high byte every controller of this kind ignores.</summary>
    public void WriteIndex(byte value)
    {
        _hasHighByte = false;
        if (_hasHighIndex)
        {
            _index = value;
        }
        _hasHighIndex = !_hasHighIndex;
    }

    /// <summary>One transfer of the selected register's data.</summary>
    public void WriteData(byte value)
    {
        _hasHighIndex = false;
        if (!_hasHighByte)
        {
            _highByte = value;
            _hasHighByte = true;
            return;
        }
        _hasHighByte = false;
        ushort word = (ushort)((_highByte << 8) | value);
        if (_index == MemoryData)
        {
            WritePixel(word);
            return;
        }
        switch (_index)
        {
            case HorizontalAddress:
                _horizontal = word & HorizontalMask;
                break;
            case VerticalAddress:
                _vertical = word & VerticalMask;
                break;
            case WindowLeft or WindowRight:
                word &= HorizontalMask;
                break;
            case WindowTop or WindowBottom:
                word &= VerticalMask;
                break;
        }
        _registers[_index] = word;
    }

    /// <summary>
    /// Draws the picture of a panel mounted on its side, 320 x 240: its rows run from left to
    /// right, and the last pixel of each is at the top, or the first on a flipped panel.
    /// </summary>
    public void Render(Span<uint> pixels)
    {
        if ((_registers[DisplayControl] & ShowPicture) == 0)
        {
            pixels.Fill(0xff000000u);
            return;
        }
        for (int y = 0; y < PanelWidth; y++)
        {
            int column = _flipped ? y : PanelWidth - 1 - y;
            Span<uint> line = pixels.Slice(y * PanelHeight, PanelHeight);
            for (int x = 0; x < PanelHeight; x++)
            {
                line[x] = Rgb565.Expand(_memory[(x * PanelWidth) + column]);
            }
        }
    }

    internal void Reset()
    {
        Array.Clear(_registers);
        _registers[EntryMode] = HorizontalForward | VerticalForward;
        _registers[WindowRight] = PanelWidth - 1;
        _registers[WindowBottom] = PanelHeight - 1;
        Array.Clear(_memory);
        _index = 0;
        _highByte = 0;
        _hasHighByte = false;
        _hasHighIndex = false;
        _horizontal = 0;
        _vertical = 0;
    }

    internal void Archive(SessionArchive archive)
    {
        archive.Values(_memory);
        archive.Values(_registers);
        _index = archive.U8(_index);
        _highByte = archive.U8(_highByte);
        _hasHighByte = archive.Boolean(_hasHighByte);
        _hasHighIndex = archive.Boolean(_hasHighIndex);
        _horizontal = archive.I32(_horizontal);
        _vertical = archive.I32(_vertical);
        if (_horizontal is < 0 or > ushort.MaxValue || _vertical is < 0 or > ushort.MaxValue)
        {
            throw new InvalidDataException("Invalid LCD controller state.");
        }
    }

    private void WritePixel(ushort color)
    {
        if (_horizontal < PanelWidth && _vertical < PanelHeight)
        {
            _memory[(_vertical * PanelWidth) + _horizontal] = color;
        }
        int mode = _registers[EntryMode];
        bool right = (mode & HorizontalForward) != 0;
        bool down = (mode & VerticalForward) != 0;
        if ((mode & VerticalFirst) != 0)
        {
            if (Step(ref _vertical, down, _registers[WindowTop], _registers[WindowBottom]))
            {
                Step(ref _horizontal, right, _registers[WindowLeft], _registers[WindowRight]);
            }
        }
        else if (Step(ref _horizontal, right, _registers[WindowLeft], _registers[WindowRight]))
        {
            Step(ref _vertical, down, _registers[WindowTop], _registers[WindowBottom]);
        }
    }

    /// <summary>Moves the address one pixel within the window; true when it went past the end and started over.</summary>
    private static bool Step(ref int address, bool forward, int first, int last)
    {
        if (address == (forward ? last : first))
        {
            address = forward ? first : last;
            return true;
        }
        address = (address + (forward ? 1 : -1)) & ushort.MaxValue;
        return false;
    }
}
