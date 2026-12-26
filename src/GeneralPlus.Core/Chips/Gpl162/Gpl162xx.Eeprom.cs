// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// A serial EEPROM on two pins of one port, which firmware clocks in software.
public sealed partial class Gpl162xx
{
    private SerialEeprom? _eeprom;
    private int _eepromPort;
    private ushort _eepromClock;
    private ushort _eepromData;
    private bool _eepromDataHigh;

    /// <summary>
    /// Wires an EEPROM to a port. It then drives the data pin; the port's other
    /// inputs still read <see cref="Buttons"/>.
    /// </summary>
    /// <param name="device">The EEPROM, which keeps its contents across resets.</param>
    /// <param name="port">Port of both lines: 0 for A through 3 for D.</param>
    /// <param name="clock">Port bit of the clock line.</param>
    /// <param name="data">Port bit of the bidirectional data line.</param>
    public void ConnectEeprom(SerialEeprom device, int port, int clock, int data)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)port, (uint)PortCount, nameof(port));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)clock, 15u, nameof(clock));
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)data, 15u, nameof(data));
        ArgumentOutOfRangeException.ThrowIfEqual(clock, data);
        _eeprom = device;
        _eepromPort = port;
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
        int data = PortData(_eepromPort);
        int levels = _memory[data + 1] | ~_memory[data + 2];
        _eepromDataHigh = _eeprom.Update((levels & _eepromClock) != 0, (levels & _eepromData) != 0);
    }

    /// <summary>The levels outside the chip on a port's pins.</summary>
    private ushort ExternalLevels(int port)
    {
        int levels = Buttons[port];
        if (port == _eepromPort && _eeprom is not null)
        {
            levels = WithLevel(levels, _eepromData, _eepromDataHigh);
        }
        if (port == _blinkerOutput.Port && _blinkerStops.Length != 0)
        {
            levels = WithLevel(levels, 1 << _blinkerOutput.Bit, BlinkerHigh());
        }
        if (_hasInfrared && port == _infraredReceiver.Port)
        {
            levels = WithLevel(levels, 1 << _infraredReceiver.Bit, InfraredReceiverHigh());
        }
        return (ushort)levels;
    }

    private static int WithLevel(int levels, int pin, bool high)
    {
        return high ? levels | pin : levels & ~pin;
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
