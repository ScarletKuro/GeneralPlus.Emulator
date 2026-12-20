// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of the SPI register handlers in src/machine.cpp.
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Chips.Gpl951xx;

/// <summary>
/// The SoC's SPI master at 0x7b40-0x7b48: issues a command with an optional
/// address to the serial flash and collects reply bytes in a 32-byte receive FIFO.
/// </summary>
public sealed partial class SpiController
{
    private readonly ushort[] _memory;
    private readonly SpiFlash _flash;
    private readonly Queue<byte> _receiveFifo = new();

    /// <summary>Bytes waiting in the receive FIFO.</summary>
    public int ReceiveCount => _receiveFifo.Count;

    /// <summary>Connect the controller to the bus's register storage and the flash chip.</summary>
    /// <param name="memory">Bus memory holding the SPI registers at 0x7b40-0x7b48.</param>
    /// <param name="flash">The serial flash on the SPI bus.</param>
    public SpiController(ushort[] memory, SpiFlash flash)
    {
        ArgumentNullException.ThrowIfNull(memory);
        ArgumentNullException.ThrowIfNull(flash);
        if (memory.Length < 0x7b49)
        {
            throw new ArgumentException("The SPI register bank is missing.", nameof(memory));
        }

        _memory = memory;
        _flash = flash;
    }

    /// <summary>Empty the receive FIFO and end any flash command in progress.</summary>
    public void Reset()
    {
        _receiveFifo.Clear();
        _flash.Reset();
    }

    /// <summary>
    /// Control register 0x7b40 as read: the stored value with bits 15 and 0
    /// forced high, and bit 14 set while the receive FIFO is empty.
    /// </summary>
    public ushort ReadControl()
    {
        ushort value = (ushort)(_memory[0x7b40] | 0x8001);
        if (_receiveFifo.Count == 0)
        {
            value |= 0x4000;
        }

        return value;
    }

    /// <summary>Called after the memory bus stores the register's new value.</summary>
    public void WriteRegister(uint address, ushort value)
    {
        switch (address)
        {
            case 0x7b41:
                BeginCommand((byte)value);
                break;

            case 0x7b45:
                Push(_flash.Transfer((byte)value));
                break;

            case 0x7b46:
                byte low = Pop();
                byte high = Pop();
                _memory[address] = (ushort)(low | (high << 8));
                break;
        }
    }

    private void BeginCommand(byte command)
    {
        _flash.Begin(command);
        _receiveFifo.Clear();

        if ((_memory[0x7b42] & 0x1000) == 0)
        {
            uint address = _memory[0x7b43] | ((uint)_memory[0x7b44] << 16);
            if (SpiFlash.AddressByteCount(command) == 4)
            {
                _flash.Transfer((byte)(address >> 24));
            }
            _flash.Transfer((byte)(address >> 16));
            _flash.Transfer((byte)(address >> 8));
            _flash.Transfer((byte)address);
        }

        int count = Math.Min((int)_memory[0x7b48], 512);
        for (int i = 0; i < count; i++)
        {
            // The reference keeps clocking the flash even when the FIFO is full.
            Push(_flash.Transfer(0));
        }
    }

    private void Push(byte value)
    {
        if (_receiveFifo.Count < 32)
        {
            _receiveFifo.Enqueue(value);
        }
    }

    private byte Pop()
    {
        if (_receiveFifo.TryDequeue(out byte value))
        {
            return value;
        }

        return 0;
    }
}
