// SPDX-License-Identifier: GPL-2.0-or-later
// Independently implemented from the register descriptions of Bosch Sensortec's BMA150 datasheet.
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.External;

/// <summary>
/// Bosch BMA150 three-axis accelerometer, also sold as the SMB380: identity, reset, sleep,
/// range and ten-bit samples. A new sample is always ready; bandwidth, temperature,
/// interrupts, self-test and the calibration memory are not modelled.
/// </summary>
public sealed class Bma150 : MotionSensor
{
    private const byte ChipId = 0x00;
    private const byte FirstSample = 0x02;
    private const byte LastSample = 0x07;
    private const byte Control = 0x0a;
    private const byte Settings = 0x14;
    private const byte Interface = 0x15;

    private const byte SoftReset = 0x02;
    private const byte Sleep = 0x01;
    private const byte NewData = 0x01;

    // The sample registers keep the last conversion while the sensor sleeps.
    private readonly ushort[] _heldSamples = new ushort[3];

    /// <summary>Creates a sensor in its power-on state.</summary>
    public Bma150()
    {
        Reset();
    }

    private bool Sleeping => (Registers[Control] & Sleep) != 0;

    /// <inheritdoc/>
    public override byte ReadRegister(byte register)
    {
        register &= 0x7f;
        if (register == ChipId)
        {
            return 0x02;
        }
        if (register is < FirstSample or > LastSample)
        {
            return Registers[register];
        }
        int axis = (register - FirstSample) / 2;
        ushort sample = Sleeping ? _heldSamples[axis] : Convert(axis);
        return (register & 1) == 0 ? (byte)(sample | (Sleeping ? 0 : NewData)) : (byte)(sample >> 8);
    }

    /// <inheritdoc/>
    public override void WriteRegister(byte register, byte value)
    {
        register &= 0x7f;
        if (register < Control)
        {
            return;
        }
        if (register == Control)
        {
            if ((value & SoftReset) != 0)
            {
                Reset();
                return;
            }
            if (!Sleeping && (value & Sleep) != 0)
            {
                for (int axis = 0; axis < _heldSamples.Length; axis++)
                {
                    _heldSamples[axis] = Convert(axis);
                }
            }
        }
        Registers[register] = value;
    }

    /// <inheritdoc/>
    internal override void Reset()
    {
        base.Reset();
        Registers[Settings] = 0x0e;
        Registers[Interface] = 0x80;
        Array.Clear(_heldSamples);
    }

    // Ten bits, left-justified; 256 steps to one g in the range of 2 g, half as many in each wider one.
    private ushort Convert(int axis)
    {
        int range = Math.Min((Registers[Settings] >> 3) & 3, 2);
        int sample = Math.Clamp(Acceleration[axis] * (256 >> range) / 1000, -512, 511);
        return (ushort)(sample << 6);
    }

    internal override void Archive(SessionArchive archive)
    {
        base.Archive(archive);
        archive.Values(_heldSamples);
    }
}
