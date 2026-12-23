// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951;

/// <summary>
/// The I²C controller as a bus master. Each byte completes at once and holds the
/// bus until firmware clears its flag, which starts the next one. Slave modes,
/// the clock rate and the interrupt are not modelled.
/// </summary>
public sealed partial class Gpl951xx
{
    private const uint I2cControl = 0x78c0;
    private const uint I2cStatus = 0x78c1;
    private const uint I2cData = 0x78c3;
    private const uint I2cEnable = 0x78c6;

    // Control register.
    private const ushort I2cAcknowledge = 0x0080;
    private const ushort I2cByteDone = 0x0010;

    // Status register.
    private const ushort I2cMasterMode = 0x0080;
    private const ushort I2cTransmit = 0x0040;
    private const ushort I2cBusy = 0x0020;
    private const ushort I2cOutputEnable = 0x0010;
    private const ushort I2cNotAcknowledged = 0x0001;

    private I2cMaster I2cBus => new(MotionWiring is { Pins: null } ? _motionBus : null);

    private void MapI2cRegisters(RegisterMap map)
    {
        map.MapWrite(I2cControl, (address, old, value) =>
        {
            bool cleared = (old & value & I2cByteDone) != 0;
            _memory[address] = (ushort)((value & ~I2cByteDone) | (old & ~value & I2cByteDone));
            if (cleared && (_memory[I2cStatus] & I2cBusy) != 0)
            {
                TransferI2cByte();
            }
        });
        map.MapWrite(I2cStatus, (address, old, value) =>
        {
            _memory[address] = (ushort)((value & 0xf0) | (old & 0x0f));
            if ((_memory[I2cEnable] & 1) == 0 || (value & I2cMasterMode) == 0 || (value & I2cOutputEnable) == 0)
            {
                _memory[address] &= unchecked((ushort)~I2cBusy);
            }
            else if ((value & I2cBusy) != 0)
            {
                I2cBus.Start();
                SendI2cByte();
            }
            else if ((old & I2cBusy) != 0)
            {
                I2cBus.Stop();
            }
        });
        map.MapWrite(I2cEnable, (_, _, value) =>
        {
            if ((value & 1) == 0)
            {
                // Disabling the controller lets go of the bus and forgets the transfer.
                I2cBus.Stop();
                _memory[I2cControl] &= unchecked((ushort)~I2cByteDone);
                _memory[I2cStatus] = 0;
            }
        });
    }

    private void TransferI2cByte()
    {
        if ((_memory[I2cStatus] & I2cTransmit) != 0)
        {
            SendI2cByte();
            return;
        }
        bool acknowledge = (_memory[I2cControl] & I2cAcknowledge) != 0;
        _memory[I2cData] = I2cBus.Receive(acknowledge);
        CompleteI2cByte(acknowledge);
    }

    private void SendI2cByte()
    {
        CompleteI2cByte(I2cBus.Send((byte)_memory[I2cData]));
    }

    private void CompleteI2cByte(bool acknowledged)
    {
        _memory[I2cControl] |= I2cByteDone;
        _memory[I2cStatus] = (ushort)((_memory[I2cStatus] & ~I2cNotAcknowledged) | (acknowledged ? 0 : I2cNotAcknowledged));
    }
}
