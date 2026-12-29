// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from Senodia SH3001 datasheet, revision 1.7.
namespace GeneralPlus.Core.External;

/// <summary>SH3001 register interface and six-axis sample inputs. FIFO and gesture IRQs are not yet modeled.</summary>
public sealed class Sh3001 : MotionSensor
{
    /// <summary>Create a sensor at rest with 1 g on +Z and its accelerometer and gyroscope range registers at power-on defaults.</summary>
    public Sh3001()
    {
        Reset();
    }

    /// <inheritdoc/>
    internal override void Reset()
    {
        base.Reset();
        Registers[0x25] = 5;
        Registers[0x8f] = 6;
        Registers[0x9f] = 6;
        Registers[0xaf] = 6;
    }

    /// <summary>
    /// Read a register over I2C. Registers 0x00-0x0b return the current
    /// acceleration and angular-rate samples as little-endian 16-bit values
    /// scaled by the configured ranges; 0x0f returns the chip ID 0x61.
    /// </summary>
    /// <param name="register">Register address.</param>
    public override byte ReadRegister(byte register)
    {
        if (register == 0x0f)
        {
            return 0x61;
        }
        if (register < 12)
        {
            int axis = register / 2;
            int sample;
            if (axis < 3)
            {
                int range = Math.Clamp(Registers[0x25] & 7, 2, 5);
                int sensitivity = 2048 << (range - 2);
                sample = Acceleration[axis] * sensitivity / 1000;
            }
            else
            {
                int range = Math.Clamp(Registers[0x8f + ((axis - 3) * 0x10)] & 7, 2, 6);
                int degreesPerSecond = 125 << (range - 2);
                sample = Rotation[axis - 3] * 32768 / degreesPerSecond;
            }
            ushort bits = unchecked((ushort)(short)Math.Clamp(sample, short.MinValue, short.MaxValue));
            return (byte)(register % 2 == 0 ? bits : bits >> 8);
        }
        return Registers[register];
    }

    /// <summary>Write a register over I2C; the read-only registers below 0x20 and 0xcf ignore writes.</summary>
    /// <param name="register">Register address.</param>
    /// <param name="value">Byte written by the firmware.</param>
    public override void WriteRegister(byte register, byte value)
    {
        if (register is >= 0x20 and not 0xcf)
        {
            Registers[register] = value;
        }
    }
}
