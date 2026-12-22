// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// A serial EEPROM on two port D pins, which firmware clocks in software.
public sealed partial class Gpl16238B
{
    private const int SerialPort = 3;
    private const uint SerialPortData = 0x7860 + SerialPort * 8;
    private Ft24c08a? _eeprom;
    private ushort _eepromClock;
    private ushort _eepromData;
    private bool _eepromDataHigh;

    /// <summary>
    /// Wires an EEPROM to port D. It then drives the data pin; the port's other
    /// inputs read low and <see cref="Buttons"/> does not reach them.
    /// </summary>
    /// <param name="device">The EEPROM, which keeps its contents across resets.</param>
    /// <param name="clock">Port D bit of the clock line.</param>
    /// <param name="data">Port D bit of the bidirectional data line.</param>
    public void ConnectEeprom(Ft24c08a device, int clock, int data)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)clock, 15u, nameof(clock));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)data, 15u, nameof(data));
        ArgumentOutOfRangeException.ThrowIfEqual(clock, data);
        _eeprom = device;
        _eepromClock = (ushort)(1 << clock);
        _eepromData = (ushort)(1 << data);
        UpdateEeprom();
    }

    /// <summary>The device sees every latch and direction change. An input pin floats high on the open-drain bus.</summary>
    private void UpdateEeprom()
    {
        if (_eeprom is null)
        {
            return;
        }
        int levels = _memory[SerialPortData + 1] | ~_memory[SerialPortData + 2];
        _eepromDataHigh = _eeprom.Update((levels & _eepromClock) != 0, (levels & _eepromData) != 0);
    }

    /// <summary>The levels outside the chip on a port's pins.</summary>
    private ushort ExternalLevels(int port)
    {
        if (port != SerialPort || _eeprom is null)
        {
            return Buttons[port];
        }
        return _eepromDataHigh ? _eepromData : (ushort)0;
    }

    private void ArchiveEeprom(SessionArchive archive)
    {
        if (archive.Boolean(_eeprom is not null) != (_eeprom is not null))
        {
            throw new InvalidDataException("Session uses different storage wiring.");
        }
        _eeprom?.ArchiveTransfer(archive);
        _eepromDataHigh = archive.Boolean(_eepromDataHigh);
    }
}
