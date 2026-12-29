// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private I2cRegisterSlave? _motionBus;

    /// <summary>The motion sensor on the board, or null when none is fitted.</summary>
    public MotionSensor? MotionSensor { get; private set; }

    /// <summary>How the motion sensor is connected, or null when none is fitted.</summary>
    public MotionSensorWiring? MotionWiring { get; private set; }

    /// <summary>
    /// Fit a motion sensor. Repeating the current wiring keeps the existing
    /// sensor; new wiring replaces it with one in its power-on state.
    /// </summary>
    /// <param name="wiring">The sensor and its connection.</param>
    public void ConfigureMotionSensor(MotionSensorWiring wiring)
    {
        if (wiring.Address is < 8 or > 0x77 || wiring.Pins is { IsValid: false } || !Enum.IsDefined(wiring.Model))
        {
            throw new ArgumentOutOfRangeException(nameof(wiring));
        }
        if (MotionWiring == wiring)
        {
            return;
        }
        MotionWiring = wiring;
        MotionSensor = wiring.Model switch
        {
            MotionSensorModel.Da217 => new Da217(),
            MotionSensorModel.Lis3dh => new Lis3dh(),
            _ => new Sh3001()
        };
        ResetMotionBus();
    }

    /// <summary>Remove the motion sensor so its I²C pins carry only the board's input levels.</summary>
    public void DisconnectMotionSensor()
    {
        MotionWiring = null;
        MotionSensor = null;
        _motionBus = null;
    }

    private void UpdateMotionBus(uint address)
    {
        if (_motionBus is null || MotionWiring?.Pins is not { } pins || address < 0x7860 || address >= 0x7890)
        {
            return;
        }
        bool clock = HostPinHigh(pins.ClockPort, pins.ClockBit);
        bool data = HostPinHigh(pins.DataPort, pins.DataBit);
        _motionBus.Update(clock, data);
    }

    private bool HostPinHigh(int port, int bit)
    {
        int first = 0x7860 + (port * 8);
        ushort mask = (ushort)(1 << bit);
        ushort levels = (_memory[first + 2] & mask) == 0 ? Buttons[port] : _memory[first + 1];
        return (levels & mask) != 0;
    }

    private void ResetMotionBus()
    {
        if (MotionSensor is { } sensor && MotionWiring is { } wiring)
        {
            _motionBus = new I2cRegisterSlave(wiring.Address, sensor.ReadRegister, sensor.WriteRegister,
                nextRegister: sensor.NextRegister);
        }
    }

    // Released layouts only know an SH3001 on GPIO pins.
    private void ArchiveMotion(SessionArchive archive, uint version)
    {
        bool enabled = archive.Boolean(MotionSensor is not null);
        if (!enabled)
        {
            DisconnectMotionSensor();
            return;
        }
        var model = MotionSensorModel.Sh3001;
        bool onPins = true;
        MotionSensorWiring current = MotionWiring.GetValueOrDefault();
        if (version >= SensorCheckpointVersion)
        {
            model = (MotionSensorModel)archive.I32((int)current.Model);
            onPins = archive.Boolean(current.Pins is not null);
        }
        else if (!archive.Reading && current is not { Model: MotionSensorModel.Sh3001, Pins: not null })
        {
            throw new NotSupportedException("Released checkpoint layouts hold only an SH3001 on GPIO pins.");
        }
        I2cPins? pins = null;
        if (onPins)
        {
            I2cPins wired = current.Pins.GetValueOrDefault();
            int clockPort = archive.I32(wired.ClockPort);
            int clockBit = archive.I32(wired.ClockBit);
            int dataPort = archive.I32(wired.DataPort);
            int dataBit = archive.I32(wired.DataBit);
            pins = new I2cPins(clockPort, clockBit, dataPort, dataBit);
        }
        byte address = archive.U8(current.Address);
        ConfigureMotionSensor(new MotionSensorWiring(model, address, pins));
        MotionSensor?.Archive(archive);
        _motionBus?.Archive(archive);
    }
}
