// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>Open-drain I²C slave with an eight-bit register pointer and sequential transfers.</summary>
internal sealed class I2cRegisterSlave(byte address, Func<byte, byte> read, Action<byte, byte> write,
    Func<byte, bool>? selectDevice = null, Action<byte>? setPointer = null, Func<byte, byte>? nextRegister = null)
{
    private bool _clock = true;
    private bool _data = true;
    private int _stage;
    private int _bits;
    private byte _value;
    private byte _register;
    private bool _selected;
    private bool _reading;
    private bool _acknowledge;
    private bool _ackClock;
    private bool _masterAck;

    public bool PullDataLow { get; private set; }

    public void Update(bool clock, bool hostData)
    {
        bool data = hostData && !PullDataLow;
        if (clock && _clock && data != _data)
        {
            // A repeated START keeps the register pointer.
            _stage = data ? 0 : 1;
            _bits = 0;
            _value = 0;
            _selected = false;
            _reading = false;
            _acknowledge = false;
            _ackClock = false;
            PullDataLow = false;
        }
        else if (clock && !_clock)
        {
            RisingEdge(hostData);
        }
        else if (!clock && _clock)
        {
            FallingEdge();
        }
        _clock = clock;
        _data = hostData && !PullDataLow;
    }

    private void RisingEdge(bool data)
    {
        if (_stage is >= 1 and <= 3 && !_ackClock && !_acknowledge)
        {
            _value = (byte)((_value << 1) | (data ? 1 : 0));
            if (++_bits == 8)
            {
                if (_stage == 1)
                {
                    _selected = selectDevice?.Invoke((byte)(_value >> 1)) ?? ((_value >> 1) == address);
                    _reading = (_value & 1) != 0;
                }
                else if (_selected && _stage == 2)
                {
                    _register = _value;
                    setPointer?.Invoke(_register);
                }
                else if (_selected)
                {
                    write(_register, _value);
                    Advance();
                }
                _acknowledge = true;
            }
        }
        else if (_stage == 4)
        {
            _bits++;
        }
        else if (_stage == 5)
        {
            _masterAck = !data;
        }
    }

    private void FallingEdge()
    {
        if (_acknowledge)
        {
            PullDataLow = _selected;
            _acknowledge = false;
            _ackClock = true;
        }
        else if (_ackClock)
        {
            _ackClock = false;
            PullDataLow = false;
            _bits = 0;
            _value = 0;
            if (!_selected)
            {
                _stage = 0;
            }
            else if (_reading)
            {
                BeginRead();
            }
            else
            {
                _stage = _stage == 1 ? 2 : 3;
            }
        }
        else if (_stage == 4)
        {
            if (_bits == 8)
            {
                PullDataLow = false;
                _stage = 5;
            }
            else
            {
                PullDataLow = (_value & (0x80 >> _bits)) == 0;
            }
        }
        else if (_stage == 5)
        {
            if (_masterAck)
            {
                BeginRead();
            }
            else
            {
                _stage = 0;
                PullDataLow = false;
            }
        }
    }

    private void BeginRead()
    {
        _stage = 4;
        _bits = 0;
        _value = read(_register);
        Advance();
        PullDataLow = (_value & 0x80) == 0;
    }

    private void Advance()
    {
        _register = nextRegister?.Invoke(_register) ?? (byte)(_register + 1);
    }

    internal void Archive(SessionArchive archive)
    {
        _clock = archive.Boolean(_clock);
        _data = archive.Boolean(_data);
        _stage = archive.I32(_stage);
        _bits = archive.I32(_bits);
        _value = archive.U8(_value);
        _register = archive.U8(_register);
        _selected = archive.Boolean(_selected);
        _reading = archive.Boolean(_reading);
        _acknowledge = archive.Boolean(_acknowledge);
        _ackClock = archive.Boolean(_ackClock);
        _masterAck = archive.Boolean(_masterAck);
        PullDataLow = archive.Boolean(PullDataLow);
        if (_stage is < 0 or > 5 || _bits is < 0 or > 8)
        {
            throw new InvalidDataException("Invalid I²C transfer state.");
        }
    }
}
