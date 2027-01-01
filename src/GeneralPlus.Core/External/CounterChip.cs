// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// A small chip that keeps a 16-bit number for the firmware of a multi-game handheld, which
/// has it count through the list of games. The CPU clocks in a command byte, highest bit
/// first, and waits after each level of the clock until the chip's ready line follows it.
/// Two commands answer with a byte; those with a value take a second byte. Between commands
/// the CPU drives the ready line itself.
/// </summary>
/// <remarks>
/// Worked out from firmware's driver and every command it sends; the part is unknown. It
/// works on one half of the number at a time, the low one first, and adds and subtracts as a
/// 6502 does: with the carry, which a subtraction that borrows clears. Firmware sets it with
/// 09h, after which adding 3 moves it one row of four games on. After working on a half it
/// sends 26h or 0Bh, where nothing shows an effect of their own.
/// </remarks>
public sealed class CounterChip
{
    private const int ReadLow = 0x00;
    private const int ReadHigh = 0x01;
    private const int LoadLow = 0x02;
    private const int LoadHigh = 0x03;
    private const int AddValue = 0x04;
    private const int SubtractValue = 0x05;
    private const int FirstPlainCommand = 0x09;
    private const int SetCarry = 0x09;
    private const int SelectHigh = 0x0c;
    private const int SelectLow = 0x16;
    // What a value is sent with added to it, next to the command itself.
    private const int ValueOffset = 6;

    private const int ConstantCount = 3;
    // Each of these stands for one command per constant.
    private const int LoadConstantLow = 0x0f;
    private const int LoadConstantHigh = 0x1a;
    private const int StoreConstantLow = 0x1f;
    private const int StoreConstantHigh = 0x2a;
    private const int AddConstantLow = 0x2f;
    private const int AddConstantHigh = 0x32;
    private const int SubtractConstantLow = 0x37;
    private const int SubtractConstantHigh = 0x3a;

    private const int NoCommand = -1;

    private readonly byte[] _constantsLow = new byte[ConstantCount];
    private readonly byte[] _constantsHigh = new byte[ConstantCount];
    private byte _low;
    private byte _high;
    private bool _carry;
    private bool _highSelected;
    private byte _shifter;
    private int _bits;
    private int _command;

    /// <summary>A chip that holds zero.</summary>
    public CounterChip() => Reset();

    /// <summary>The level of the ready line, which follows the clock.</summary>
    public bool Ready { get; private set; }

    /// <summary>Whether the chip drives the data line, for a byte the CPU reads.</summary>
    public bool Drives => _command is ReadLow or ReadHigh;

    /// <summary>The level the chip gives the data line while it drives it.</summary>
    public bool Output => (_shifter & 0x80) != 0;

    /// <summary>Returns to the state after power-up.</summary>
    public void Reset()
    {
        Array.Clear(_constantsLow);
        Array.Clear(_constantsHigh);
        _low = 0;
        _high = 0;
        _carry = false;
        _highSelected = false;
        _shifter = 0;
        _bits = 0;
        _command = NoCommand;
        Ready = false;
    }

    /// <summary>Takes the levels of the lines; a rising clock moves a bit.</summary>
    /// <param name="selected">Whether the CPU leaves the ready line to the chip; a command starts with that.</param>
    /// <param name="clock">The clock line.</param>
    /// <param name="data">The data line, when the CPU drives it.</param>
    public void Update(bool selected, bool clock, bool data)
    {
        bool rising = clock && !Ready;
        Ready = clock;
        if (!selected)
        {
            _bits = 0;
            _command = NoCommand;
            return;
        }
        if (!rising)
        {
            return;
        }
        _shifter = (byte)((_shifter << 1) | (data && !Drives ? 1 : 0));
        _bits++;
        if (_bits < 8)
        {
            return;
        }
        _bits = 0;
        if (_command == NoCommand)
        {
            Begin(_shifter);
            return;
        }
        int command = _command;
        _command = NoCommand;
        if (command > ReadHigh)
        {
            ExecuteWithValue(command, (byte)(_shifter - command - ValueOffset));
        }
    }

    internal void Archive(SessionArchive archive)
    {
        archive.Values(_constantsLow);
        archive.Values(_constantsHigh);
        _low = archive.U8(_low);
        _high = archive.U8(_high);
        _carry = archive.Boolean(_carry);
        _highSelected = archive.Boolean(_highSelected);
        _shifter = archive.U8(_shifter);
        _bits = archive.I32(_bits);
        _command = archive.I32(_command);
        Ready = archive.Boolean(Ready);
        if (_bits is < 0 or > 7 || _command is < NoCommand or >= FirstPlainCommand)
        {
            throw new InvalidDataException("Invalid counter chip state.");
        }
    }

    private void Begin(byte command)
    {
        if (command >= FirstPlainCommand)
        {
            Execute(command);
            return;
        }
        _command = command;
        _shifter = command switch
        {
            ReadLow => _low,
            ReadHigh => _high,
            _ => 0
        };
    }

    private void ExecuteWithValue(int command, byte value)
    {
        switch (command)
        {
            case LoadLow:
                _low = value;
                break;
            case LoadHigh:
                _high = value;
                break;
            case AddValue when _highSelected:
                AddToHigh(value);
                break;
            case AddValue:
                AddToLow(value);
                break;
            case SubtractValue when _highSelected:
                SubtractFromHigh(value);
                break;
            case SubtractValue:
                SubtractFromLow(value);
                break;
        }
    }

    private void Execute(int command)
    {
        switch (command)
        {
            case SetCarry:
                _carry = true;
                break;
            case SelectHigh:
                _highSelected = true;
                break;
            case SelectLow:
                _highSelected = false;
                break;
            case >= LoadConstantLow and < LoadConstantLow + ConstantCount:
                _low = _constantsLow[command - LoadConstantLow];
                break;
            case >= LoadConstantHigh and < LoadConstantHigh + ConstantCount:
                _high = _constantsHigh[command - LoadConstantHigh];
                break;
            case >= StoreConstantLow and < StoreConstantLow + ConstantCount:
                _constantsLow[command - StoreConstantLow] = _low;
                break;
            case >= StoreConstantHigh and < StoreConstantHigh + ConstantCount:
                _constantsHigh[command - StoreConstantHigh] = _high;
                break;
            case >= AddConstantLow and < AddConstantLow + ConstantCount:
                AddToLow(_constantsLow[command - AddConstantLow]);
                break;
            case >= AddConstantHigh and < AddConstantHigh + ConstantCount:
                AddToHigh(_constantsHigh[command - AddConstantHigh]);
                break;
            case >= SubtractConstantLow and < SubtractConstantLow + ConstantCount:
                SubtractFromLow(_constantsLow[command - SubtractConstantLow]);
                break;
            case >= SubtractConstantHigh and < SubtractConstantHigh + ConstantCount:
                SubtractFromHigh(_constantsHigh[command - SubtractConstantHigh]);
                break;
        }
    }

    private void AddToLow(byte value) => _low = Add(_low, value);

    private void AddToHigh(byte value) => _high = Add(_high, value);

    private void SubtractFromLow(byte value) => _low = Add(_low, (byte)~value);

    private void SubtractFromHigh(byte value) => _high = Add(_high, (byte)~value);

    private byte Add(byte half, byte value)
    {
        int sum = half + value + (_carry ? 1 : 0);
        _carry = sum > byte.MaxValue;
        return (byte)sum;
    }
}
