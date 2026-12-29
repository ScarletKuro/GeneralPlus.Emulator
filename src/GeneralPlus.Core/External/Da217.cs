// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from MiraMEMS da217 datasheet, revision 0.2.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// DA217 three-axis accelerometer: register interface, ranges, resolution, axis
/// settings and suspend mode. Its FIFO, high-pass filter, interrupts, step
/// counter and output data rate are not modelled.
/// </summary>
public sealed class Da217 : MotionSensor
{
    private const byte Configuration = 0x00;
    private const byte ChipId = 0x01;
    private const byte FirstSample = 0x02;
    private const byte LastSample = 0x07;
    private const byte ResolutionRange = 0x0f;
    private const byte AxisDisable = 0x10;
    private const byte Mode = 0x11;
    private const byte SwapPolarity = 0x12;
    private const byte DefaultSwapPolarity = 0x0e;
    private const byte SoftReset = 0x24;
    private const byte PowerOff = 0x80;

    // Registers whose power-on value is not zero.
    private static readonly (byte Register, byte Value)[] Defaults =
    [
        (ResolutionRange, 0x40), (AxisDisable, 0x0f), (Mode, 0x9e), (SwapPolarity, DefaultSwapPolarity),
        (0x22, 0x09), (0x23, 0x30), (0x24, 0x01), (0x28, 0x14), (0x2a, 0x04), (0x2b, 0x0a),
        (0x2c, 0x18), (0x2d, 0x88), (0x33, 0x22)
    ];

    // The sample registers keep the last conversion while the sensor is suspended.
    private readonly ushort[] _suspendedSamples = new ushort[3];

    /// <summary>Create a sensor in its power-on state: suspended, with a range of 2 g.</summary>
    public Da217()
    {
        Reset();
    }

    private bool Suspended => (Registers[Mode] & PowerOff) != 0;

    /// <summary>Read a register over I²C; 0x02-0x07 hold X, Y and Z, left-justified with the low byte first.</summary>
    /// <param name="register">Register address.</param>
    public override byte ReadRegister(byte register)
    {
        if (register == ChipId)
        {
            return 0x13;
        }
        if (register is >= FirstSample and <= LastSample)
        {
            int axis = (register - FirstSample) / 2;
            ushort sample = Suspended ? _suspendedSamples[axis] : Convert(axis);
            return (byte)((register & 1) == 0 ? sample : sample >> 8);
        }
        return Registers[register];
    }

    /// <summary>Write a register over I²C; identity, sample and status registers ignore writes.</summary>
    /// <param name="register">Register address.</param>
    /// <param name="value">Byte written by the firmware.</param>
    public override void WriteRegister(byte register, byte value)
    {
        if (register == Configuration)
        {
            Registers[Configuration] = (byte)(value & ~SoftReset);
            if ((value & SoftReset) != 0)
            {
                RestoreDefaults();
            }
            return;
        }
        if (register < ResolutionRange)
        {
            return;
        }
        if (register == Mode && !Suspended && (value & PowerOff) != 0)
        {
            for (int axis = 0; axis < 3; axis++)
            {
                _suspendedSamples[axis] = Convert(axis);
            }
        }
        Registers[register] = value;
    }

    /// <inheritdoc/>
    internal override void Reset()
    {
        base.Reset();
        Registers[Configuration] = 0x81;
        RestoreDefaults();
    }

    private void RestoreDefaults()
    {
        Registers[1..].Clear();
        foreach ((byte register, byte value) in Defaults)
        {
            Registers[register] = value;
        }
        Array.Clear(_suspendedSamples);
    }

    private ushort Convert(int axis)
    {
        if ((Registers[AxisDisable] & (0x80 >> axis)) != 0)
        {
            return 0;
        }
        // The factory polarity describes how the part is packaged, so only changes to it turn an axis.
        int changed = Registers[SwapPolarity] ^ DefaultSwapPolarity;
        int source = (changed & 1) != 0 && axis < 2 ? 1 - axis : axis;
        int value = Acceleration[source];
        if ((changed & (8 >> axis)) != 0)
        {
            value = -value;
        }
        int settings = Registers[ResolutionRange];
        int range = 2000 << (settings & 3);
        int sample = Math.Clamp(value * 32768 / range, short.MinValue, short.MaxValue);
        int unusedBits = 2 + (2 * ((settings >> 2) & 3));
        return (ushort)(sample & (0xffff << unusedBits));
    }

    internal override void Archive(SessionArchive archive)
    {
        base.Archive(archive);
        archive.Values(_suspendedSamples);
    }
}
