// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// An MF RC500-family NFC reader on SPI, as far as polled ISO 14443 type A exchanges need it: the
/// FIFO, the transceive command and the registers that frame it. An exchange completes at once.
/// </summary>
public sealed class NfcReader
{
    private const int CommandRegister = 0x01;
    private const int FifoRegister = 0x02;
    private const int FifoLengthRegister = 0x04;
    private const int ControlRegister = 0x09;
    private const int ErrorRegister = 0x0a;
    private const int CollisionRegister = 0x0b;
    private const int BitFramingRegister = 0x0f;
    private const byte Transceive = 0x1e;
    private const byte FlushFifo = 0x01;
    private const byte PowerDown = 0x10;
    private const int FifoSize = 64;
    private readonly byte[] _registers = new byte[64];
    private readonly Queue<byte> _fifo = new();
    private int _writeAddress = -1;
    private bool _addressed;
    // The register value the next transferred byte returns.
    private byte _pending;

    /// <summary>The tag in front of the antenna, if any.</summary>
    public NfcTag? Tag { get; private set; }

    /// <summary>Puts a tag in front of the antenna, or takes it away with null.</summary>
    public void Present(NfcTag? tag)
    {
        Tag?.LeaveField();
        Tag = tag;
        Tag?.LeaveField();
    }

    /// <summary>Clears the registers and the FIFO; a tag stays in place.</summary>
    public void Reset()
    {
        Array.Clear(_registers);
        _fifo.Clear();
        Deselect();
        Tag?.LeaveField();
    }

    /// <summary>The chip-select line was released: the next byte is an address.</summary>
    public void Deselect()
    {
        _addressed = false;
        _writeAddress = -1;
    }

    /// <summary>
    /// Exchanges a byte. The first one of a selection holds the direction in bit 7 and the
    /// register in bits 6-1. In a read every further byte names the next register while the
    /// addressed one is returned; in a write every further byte goes to the same register.
    /// </summary>
    public byte Transfer(byte value)
    {
        if (_addressed && _writeAddress >= 0)
        {
            Write(_writeAddress, value);
            return 0;
        }
        byte result = _addressed ? _pending : (byte)0;
        if (!_addressed && (value & 0x80) == 0)
        {
            _writeAddress = (value >> 1) & 0x3f;
        }
        else if ((value & 0x80) != 0)
        {
            _pending = Read((value >> 1) & 0x3f);
        }
        _addressed = true;
        return result;
    }

    /// <summary>Saves or restores the reader; the tag in front of it is not part of its state.</summary>
    internal void Archive(SessionArchive archive)
    {
        archive.Values(_registers);
        int count = archive.I32(_fifo.Count);
        if (count is < 0 or > FifoSize)
        {
            throw new InvalidDataException("Invalid NFC reader FIFO.");
        }
        byte[] fifo = archive.Reading ? new byte[count] : _fifo.ToArray();
        archive.Values(fifo);
        _addressed = archive.Boolean(_addressed);
        _writeAddress = archive.I32(_writeAddress);
        _pending = archive.U8(_pending);
        if (_writeAddress is < -1 or > 63)
        {
            throw new InvalidDataException("Invalid NFC reader address.");
        }
        if (archive.Reading)
        {
            _fifo.Clear();
            foreach (byte value in fifo)
            {
                _fifo.Enqueue(value);
            }
            Tag?.LeaveField();
        }
    }

    private byte Read(int register)
    {
        return register switch
        {
            FifoRegister => _fifo.TryDequeue(out byte value) ? value : (byte)0,
            FifoLengthRegister => (byte)_fifo.Count,
            _ => _registers[register]
        };
    }

    private void Write(int register, byte value)
    {
        switch (register)
        {
            case FifoRegister:
                if (_fifo.Count < FifoSize)
                {
                    _fifo.Enqueue(value);
                }
                break;
            case ControlRegister:
                if ((value & FlushFifo) != 0)
                {
                    _fifo.Clear();
                }
                _registers[register] = (byte)(value & ~FlushFifo);
                if ((value & PowerDown) != 0)
                {
                    Tag?.LeaveField();
                }
                break;
            case CommandRegister:
                _registers[register] = value;
                if (value == Transceive)
                {
                    Exchange();
                }
                break;
            case FifoLengthRegister or ErrorRegister or CollisionRegister:
                break;
            default:
                _registers[register] = value;
                break;
        }
    }

    private void Exchange()
    {
        byte[] frame = _fifo.ToArray();
        _fifo.Clear();
        _registers[ErrorRegister] = 0;
        _registers[CollisionRegister] = 0;
        _registers[CommandRegister] = 0;
        if (Tag is null || (_registers[ControlRegister] & PowerDown) != 0)
        {
            return;
        }
        bool shortFrame = frame.Length == 1 && (_registers[BitFramingRegister] & 7) == 7;
        foreach (byte value in Tag.Answer(frame, shortFrame))
        {
            _fifo.Enqueue(value);
        }
    }
}
