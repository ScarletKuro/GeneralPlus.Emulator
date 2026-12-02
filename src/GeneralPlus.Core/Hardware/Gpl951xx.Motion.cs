// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private I2cRegisterSlave? _motionBus;
    private int _motionClockPort;
    private int _motionClockBit;
    private int _motionDataPort;
    private int _motionDataBit;
    private byte _motionAddress;

    public Sh3001? MotionSensor { get; private set; }

    public void ConfigureMotionSensor(int clockPort, int clockBit, int dataPort, int dataBit, byte address = 0x36)
    {
        if (clockPort is < 0 or > 5 || dataPort is < 0 or > 5 || clockBit is < 0 or > 15
            || dataBit is < 0 or > 15 || address is < 8 or > 0x77
            || (clockPort == dataPort && clockBit == dataBit))
        {
            throw new ArgumentOutOfRangeException(nameof(clockPort));
        }
        if (MotionSensor is not null && _motionClockPort == clockPort && _motionClockBit == clockBit
            && _motionDataPort == dataPort && _motionDataBit == dataBit && _motionAddress == address)
        {
            return;
        }
        _motionClockPort = clockPort;
        _motionClockBit = clockBit;
        _motionDataPort = dataPort;
        _motionDataBit = dataBit;
        _motionAddress = address;
        MotionSensor = new Sh3001();
        _motionBus = new I2cRegisterSlave(address, MotionSensor.ReadRegister, MotionSensor.WriteRegister);
    }

    public void DisconnectMotionSensor()
    {
        MotionSensor = null;
        _motionBus = null;
    }

    private void UpdateMotionBus(uint address)
    {
        if (_motionBus is null || address < 0x7860 || address >= 0x7890)
        {
            return;
        }
        bool clock = HostPinHigh(_motionClockPort, _motionClockBit);
        bool data = HostPinHigh(_motionDataPort, _motionDataBit);
        _motionBus.Update(clock, data);
    }

    private bool HostPinHigh(int port, int bit)
    {
        int first = 0x7860 + port * 8;
        ushort mask = (ushort)(1 << bit);
        ushort levels = (_memory[first + 2] & mask) == 0 ? Buttons[port] : _memory[first + 1];
        return (levels & mask) != 0;
    }

    private void ResetMotionBus()
    {
        if (MotionSensor is not null)
        {
            _motionBus = new I2cRegisterSlave(_motionAddress, MotionSensor.ReadRegister, MotionSensor.WriteRegister);
        }
    }

    private void ArchiveMotion(SessionArchive archive)
    {
        bool enabled = archive.Boolean(MotionSensor is not null);
        if (!enabled)
        {
            DisconnectMotionSensor();
            return;
        }
        int clockPort = archive.I32(_motionClockPort);
        int clockBit = archive.I32(_motionClockBit);
        int dataPort = archive.I32(_motionDataPort);
        int dataBit = archive.I32(_motionDataBit);
        byte address = archive.U8(_motionAddress);
        ConfigureMotionSensor(clockPort, clockBit, dataPort, dataBit, address);
        MotionSensor!.Archive(archive);
        _motionBus!.Archive(archive);
    }
}
