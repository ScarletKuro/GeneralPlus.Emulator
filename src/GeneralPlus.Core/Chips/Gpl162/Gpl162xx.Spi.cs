// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// The SPI controller, on boards that connect a motion sensor or boot flash to it. A transfer completes at once.
public sealed partial class Gpl162xx : IMotionMachine
{
    private const int FlashSelect = 1 << 4; // Port B, active low.
    private const uint SpiControl = 0x7940;
    private const uint SpiTransmitStatus = 0x7941;
    private const uint SpiTransmitData = 0x7942;
    private const uint SpiReceiveStatus = 0x7943;
    private const uint SpiReceiveData = 0x7944;
    private const uint SpiStatus = 0x7945;
    private const int SpiFifoBytes = 8;

    private const ushort TransmitNotFull = 0x02;
    private const ushort ReceiveNotEmpty = 0x04;
    private const ushort ReceiveFull = 0x08;
    private const byte SensorRead = 0x80;

    private readonly Queue<byte> _spiReceived = new(SpiFifoBytes);
    private readonly SpiFlash? _flash;
    private bool _flashAddressed;
    private PortPin _sensorSelect;
    private bool _sensorAddressed;
    private byte _sensorCommand;

    /// <inheritdoc/>
    public MotionSensor? MotionSensor { get; private set; }

    /// <summary>Connects a motion sensor to the SPI controller.</summary>
    /// <param name="sensor">The sensor, whose first byte in a transfer selects a register and bit 7 reading it.</param>
    /// <param name="select">The pin that selects it while low.</param>
    public void ConnectMotionSensor(MotionSensor sensor, PortPin select)
    {
        ArgumentNullException.ThrowIfNull(sensor);
        CheckPin(select, nameof(select));
        if (_flash is not null)
        {
            throw new InvalidOperationException("The board's SPI bus is wired to its boot flash.");
        }
        MotionSensor = sensor;
        _sensorSelect = select;
        ResetSpi();
    }

    private bool SensorSelected => (DrivenLow(_sensorSelect.Port) >> _sensorSelect.Bit & 1) != 0;

    private bool HasSpiDevice => MotionSensor is not null || _flash is not null;

    private bool FlashSelected => (_memory[PortData(1) + 1] & FlashSelect) == 0;

    private byte TransferToFlash(SpiFlash flash, byte sent)
    {
        if (!FlashSelected)
        {
            return byte.MaxValue;
        }
        if (_flashAddressed)
        {
            return flash.Transfer(sent);
        }
        flash.Begin(sent);
        _flashAddressed = true;
        return 0;
    }

    private void ResetSpi()
    {
        _flash?.Reset();
        _flashAddressed = false;
        _spiReceived.Clear();
        _sensorAddressed = false;
        _sensorCommand = 0;
    }

    private void MapSpiRegisters(RegisterMap map)
    {
        map.MapRead(SpiTransmitStatus, address => !HasSpiDevice ? _memory[address] : (ushort)0);
        map.MapRead(SpiReceiveStatus, address => !HasSpiDevice ? _memory[address] : (ushort)_spiReceived.Count);
        map.MapRead(SpiStatus, address => !HasSpiDevice ? _memory[address] : ReadSpiStatus());
        map.MapRead(SpiReceiveData, address => !HasSpiDevice ? _memory[address]
            : _spiReceived.TryDequeue(out byte value) ? value : (ushort)0);
        map.MapWrite(SpiTransmitData, (_, _, value) =>
        {
            if (!HasSpiDevice)
            {
                NoteUnmodelled("SPI without a known device");
                return;
            }
            byte received = _flash is not null ? TransferToFlash(_flash, (byte)value)
                : MotionSensor is not null && SensorSelected ? TransferToSensor(MotionSensor, (byte)value) : byte.MaxValue;
            if (_spiReceived.Count < SpiFifoBytes)
            {
                _spiReceived.Enqueue(received);
            }
        });
    }

    private ushort ReadSpiStatus()
    {
        int received = _spiReceived.Count;
        return (ushort)(TransmitNotFull | (received != 0 ? ReceiveNotEmpty : 0) | (received == SpiFifoBytes ? ReceiveFull : 0));
    }

    private byte TransferToSensor(MotionSensor sensor, byte sent)
    {
        if (!_sensorAddressed)
        {
            _sensorAddressed = true;
            _sensorCommand = sent;
            return byte.MaxValue;
        }
        byte register = (byte)(_sensorCommand & ~SensorRead);
        byte received = byte.MaxValue;
        if ((_sensorCommand & SensorRead) != 0)
        {
            received = sensor.ReadRegister(register);
        }
        else
        {
            sensor.WriteRegister(register, sent);
        }
        _sensorCommand = (byte)(_sensorCommand & SensorRead | sensor.NextRegister(register) & ~SensorRead);
        return received;
    }

    private void UpdateSpiSelect()
    {
        if (_flash is not null && !FlashSelected)
        {
            _flashAddressed = false;
        }
        if (MotionSensor is not null && !SensorSelected)
        {
            _sensorAddressed = false;
        }
    }

    /// <summary>Only boards with an SPI peripheral record its state and the receive FIFO.</summary>
    private void ArchiveSpi(SessionArchive archive)
    {
        if (!HasSpiDevice)
        {
            return;
        }
        if (_flash is not null)
        {
            _flashAddressed = archive.Boolean(_flashAddressed);
            _flash.ArchiveCommand(archive);
            _flash.ArchiveChanges(archive, _image.Span);
        }
        else if (MotionSensor is not null)
        {
            MotionSensor.Archive(archive);
            _sensorAddressed = archive.Boolean(_sensorAddressed);
            _sensorCommand = archive.U8(_sensorCommand);
        }
        int count = archive.I32(_spiReceived.Count);
        if (count is < 0 or > SpiFifoBytes)
        {
            throw new InvalidDataException("Invalid SPI receive buffer.");
        }
        byte[] received = new byte[count];
        if (!archive.Reading)
        {
            _spiReceived.CopyTo(received, 0);
        }
        archive.Values(received);
        if (archive.Reading)
        {
            _spiReceived.Clear();
            foreach (byte value in received)
            {
                _spiReceived.Enqueue(value);
            }
        }
    }
}
