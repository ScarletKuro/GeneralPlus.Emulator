// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from the STMicroelectronics LIS3DH datasheet, DocID17530.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// LIS3DH three-axis accelerometer, whose registers several other makers' parts copy:
/// identity, power and axis enables, resolution and range. A new sample is always
/// ready; the output data rate, high-pass filter, FIFO, interrupts, self-test, big-endian
/// output and auxiliary ADC are not modelled.
/// </summary>
public sealed class Lis3dh : MotionSensor
{
    private const byte WhoAmI = 0x0f;
    private const byte Control1 = 0x20;
    private const byte Control4 = 0x23;
    private const byte Control5 = 0x24;
    private const byte Status = 0x27;
    private const byte FirstSample = 0x28;
    private const byte LastSample = 0x2d;
    private const byte AutoIncrement = 0x80;

    private const byte DataRate = 0xf0;
    private const byte LowPower = 0x08;
    private const byte AxisEnables = 0x07;
    private const byte HighResolution = 0x08;
    private const byte Reboot = 0x80;

    // Milli-g for each step of a 12-bit sample, by range: ±2, ±4, ±8 and ±16 g.
    private static readonly int[] Sensitivity = [1, 2, 4, 12];

    // The sample registers keep the last conversion while the sensor is powered down.
    private readonly ushort[] _heldSamples = new ushort[3];

    /// <summary>Creates a sensor in its power-on state: powered down, with its axes enabled.</summary>
    public Lis3dh()
    {
        Reset();
    }

    /// <inheritdoc/>
    internal override void Reset()
    {
        base.Reset();
        Registers[Control1] = AxisEnables;
        Array.Clear(_heldSamples);
    }

    private bool PoweredDown => (Registers[Control1] & DataRate) == 0;

    /// <summary>The register pointer moves on only when the top bit of the address asked for it.</summary>
    internal override byte NextRegister(byte register)
    {
        return (register & AutoIncrement) != 0 ? (byte)(AutoIncrement | (register + 1)) : register;
    }

    /// <inheritdoc/>
    public override byte ReadRegister(byte register)
    {
        register &= unchecked((byte)~AutoIncrement);
        if (register is >= FirstSample and <= LastSample)
        {
            int axis = (register - FirstSample) / 2;
            ushort sample = PoweredDown ? _heldSamples[axis] : Convert(axis);
            return (byte)((register & 1) == 0 ? sample : sample >> 8);
        }
        return register switch
        {
            WhoAmI => 0x33,
            Status => PoweredDown ? (byte)0 : (byte)(0x08 | (Registers[Control1] & AxisEnables)),
            _ => Registers[register]
        };
    }

    /// <inheritdoc/>
    public override void WriteRegister(byte register, byte value)
    {
        register &= unchecked((byte)~AutoIncrement);
        if (register < Control1 || register is >= Status and <= LastSample)
        {
            return;
        }
        if (register == Control1 && !PoweredDown && (value & DataRate) == 0)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                _heldSamples[axis] = Convert(axis);
            }
        }
        Registers[register] = register == Control5 ? (byte)(value & ~Reboot) : value;
    }

    // Samples are left-justified: 12 bits wide at high resolution, 10 normally and 8 at low power.
    private ushort Convert(int axis)
    {
        if ((Registers[Control1] & (1 << axis)) == 0)
        {
            return 0;
        }
        int sensitivity = Sensitivity[(Registers[Control4] >> 4) & 3];
        int sample = Math.Clamp(Acceleration[axis] / sensitivity, -2048, 2047) << 4;
        int width = (Registers[Control1] & LowPower) != 0 ? 8 : (Registers[Control4] & HighResolution) != 0 ? 12 : 10;
        return (ushort)(sample & (0xffff << (16 - width)));
    }

    internal override void Archive(SessionArchive archive)
    {
        base.Archive(archive);
        archive.Values(_heldSamples);
    }
}
