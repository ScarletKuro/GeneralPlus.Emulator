// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// The SPI controller, on boards that connect a motion sensor or boot flash to it. A transfer completes at once.
public sealed partial class Gpl162xx : IMotionMachine
{
    private const uint SpiControl = 0x7940;
    private const uint SpiTransmitStatus = 0x7941;
    private const uint SpiTransmitData = 0x7942;
    private const uint SpiReceiveStatus = 0x7943;
    private const uint SpiReceiveData = 0x7944;
    private const uint SpiStatus = 0x7945;
    private const int SpiFifoBytes = 8;

    private const ushort SpiSoftReset = 0x800;
    private const ushort TransmitNotFull = 0x02;
    private const ushort ReceiveNotEmpty = 0x04;
    private const ushort ReceiveFull = 0x08;
    private const byte SensorRead = 0x80;

    private readonly Queue<byte> _spiReceived = new(SpiFifoBytes);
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

    private bool SensorSelected => ((DrivenLow(_sensorSelect.Port) >> _sensorSelect.Bit) & 1) != 0;

    private bool HasSpiDevice => MotionSensor is not null || _flash is not null;

    private void ResetSpi()
    {
        _flash?.Reset();
        _flashAddressed = false;
        ClearSpiFifo();
        _sensorAddressed = false;
        _sensorCommand = 0;
    }

    private void ClearSpiFifo()
    {
        _spiReceived.Clear();
        _heldFlashBytes = 0;
    }

    private ushort ReadSpiData()
    {
        if (!_spiReceived.TryDequeue(out byte received))
        {
            return 0;
        }
        if (_heldFlashBytes != 0 && _flash is not null)
        {
            _heldFlashBytes--;
            _spiReceived.Enqueue(_flash.Transfer(0));
        }
        return received;
    }

    private void MapSpiRegisters(RegisterMap map)
    {
        map.MapWrite(SpiControl, (_, _, value) =>
        {
            if (HasSpiDevice && (value & SpiSoftReset) != 0)
            {
                ClearSpiFifo();
            }
        });
        map.MapRead(SpiTransmitStatus, address => !HasSpiDevice ? _memory[address] : (ushort)0);
        map.MapRead(SpiReceiveStatus, address => !HasSpiDevice ? _memory[address] : (ushort)_spiReceived.Count);
        map.MapRead(SpiStatus, address => !HasSpiDevice ? _memory[address] : ReadSpiStatus());
        map.MapRead(SpiReceiveData, address => !HasSpiDevice ? _memory[address] : ReadSpiData());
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
            ChargeInternalRomTransfer();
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
        _sensorCommand = (byte)((_sensorCommand & SensorRead) | (sensor.NextRegister(register) & ~SensorRead));
        return received;
    }

    private void UpdateSpiSelect()
    {
        if (_flash is not null && !FlashSelected)
        {
            _flashAddressed = false;
            _heldFlashBytes = 0;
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
            ArchiveFlash(archive, _flash);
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
