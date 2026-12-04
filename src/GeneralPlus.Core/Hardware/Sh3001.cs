// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from Senodia SH3001 datasheet, revision 1.7.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Hardware;

/// <summary>SH3001 register interface and six-axis sample inputs. FIFO and gesture IRQs are not yet modeled.</summary>
public sealed class Sh3001
{
    private readonly byte[] _registers = new byte[256];
    private readonly int[] _acceleration = [0, 0, 1000];
    private readonly int[] _rotation = new int[3];

    /// <summary>Create a sensor at rest with 1 g on +Z and its accelerometer and gyroscope range registers at power-on defaults.</summary>
    public Sh3001()
    {
        _registers[0x25] = 5;
        _registers[0x8f] = 6;
        _registers[0x9f] = 6;
        _registers[0xaf] = 6;
    }

    /// <summary>Set acceleration in milli-g, including gravity.</summary>
    public void SetAcceleration(int x, int y, int z)
    {
        _acceleration[0] = Math.Clamp(x, -16000, 16000);
        _acceleration[1] = Math.Clamp(y, -16000, 16000);
        _acceleration[2] = Math.Clamp(z, -16000, 16000);
    }

    /// <summary>Set angular velocity in degrees per second.</summary>
    public void SetRotation(int x, int y, int z)
    {
        _rotation[0] = Math.Clamp(x, -2000, 2000);
        _rotation[1] = Math.Clamp(y, -2000, 2000);
        _rotation[2] = Math.Clamp(z, -2000, 2000);
    }

    /// <summary>
    /// Read a register over I2C. Registers 0x00-0x0b return the current
    /// acceleration and angular-rate samples as little-endian 16-bit values
    /// scaled by the configured ranges; 0x0f returns the chip ID 0x61.
    /// </summary>
    /// <param name="register">Register address.</param>
    public byte ReadRegister(byte register)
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
                int range = Math.Clamp(_registers[0x25] & 7, 2, 5);
                int sensitivity = 2048 << (range - 2);
                sample = _acceleration[axis] * sensitivity / 1000;
            }
            else
            {
                int range = Math.Clamp(_registers[0x8f + (axis - 3) * 0x10] & 7, 2, 6);
                int degreesPerSecond = 125 << (range - 2);
                sample = _rotation[axis - 3] * 32768 / degreesPerSecond;
            }
            ushort bits = unchecked((ushort)(short)Math.Clamp(sample, short.MinValue, short.MaxValue));
            return (byte)(register % 2 == 0 ? bits : bits >> 8);
        }
        return _registers[register];
    }

    /// <summary>Write a register over I2C; the read-only registers below 0x20 and 0xcf ignore writes.</summary>
    /// <param name="register">Register address.</param>
    /// <param name="value">Byte written by the firmware.</param>
    public void WriteRegister(byte register, byte value)
    {
        if (register is >= 0x20 and not 0xcf)
        {
            _registers[register] = value;
        }
    }

    internal void Archive(SessionArchive archive)
    {
        archive.Values(_registers);
        for (int axis = 0; axis < 3; axis++)
        {
            _acceleration[axis] = archive.I32(_acceleration[axis]);
            _rotation[axis] = archive.I32(_rotation[axis]);
            if (_acceleration[axis] is < -16000 or > 16000 || _rotation[axis] is < -2000 or > 2000)
            {
                throw new InvalidDataException("Invalid motion sensor sample.");
            }
        }
    }
}
