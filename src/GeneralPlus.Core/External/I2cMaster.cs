// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.External;

/// <summary>Drives whole I²C bytes onto a bus with at most one slave; an empty bus reads high.</summary>
internal readonly struct I2cMaster(I2cRegisterSlave? slave)
{
    /// <summary>Signal a START, or a repeated START between bytes.</summary>
    public void Start()
    {
        slave?.Update(clock: false, hostData: true);
        slave?.Update(clock: true, hostData: true);
        slave?.Update(clock: true, hostData: false);
        slave?.Update(clock: false, hostData: false);
    }

    /// <summary>Signal a STOP, which releases the bus.</summary>
    public void Stop()
    {
        slave?.Update(clock: false, hostData: false);
        slave?.Update(clock: true, hostData: false);
        slave?.Update(clock: true, hostData: true);
    }

    /// <summary>Send one byte.</summary>
    /// <returns>Whether the slave acknowledged it.</returns>
    public bool Send(byte value)
    {
        if (slave is null)
        {
            return false;
        }
        for (int bit = 7; bit >= 0; bit--)
        {
            bool high = ((value >> bit) & 1) != 0;
            slave.Update(clock: false, high);
            slave.Update(clock: true, high);
        }
        slave.Update(clock: false, hostData: true);
        bool acknowledged = slave.PullDataLow;
        slave.Update(clock: true, hostData: true);
        slave.Update(clock: false, hostData: true);
        return acknowledged;
    }

    /// <summary>Receive one byte.</summary>
    /// <param name="acknowledge">Whether to acknowledge it, which asks for another.</param>
    public byte Receive(bool acknowledge)
    {
        if (slave is null)
        {
            return byte.MaxValue;
        }
        int value = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            slave.Update(clock: true, hostData: true);
            value = (value << 1) | (slave.PullDataLow ? 0 : 1);
            slave.Update(clock: false, hostData: true);
        }
        slave.Update(clock: false, !acknowledge);
        slave.Update(clock: true, !acknowledge);
        slave.Update(clock: false, !acknowledge);
        return (byte)value;
    }
}
