// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using Xunit;

namespace GeneralPlus.Devices.Tests;

/// <summary>Reads the board's motion sensor through its registers, as firmware does.</summary>
internal static class TestSensor
{
    /// <summary>Acceleration on X, Y and Z in milli-g.</summary>
    public static (int X, int Y, int Z) Acceleration(Gpl951xx machine)
    {
        MotionSensor? sensor = machine.MotionSensor;
        Assert.NotNull(sensor);
        switch (sensor)
        {
            case Lis3dh:
                sensor.WriteRegister(0x20, 0x47);
                sensor.WriteRegister(0x23, 0x88);
                return Samples(0x28, 16000);
            case Da217:
                // Awake, at 8 g full scale.
                sensor.WriteRegister(0x11, 0);
                sensor.WriteRegister(0x0f, 0x42);
                return Samples(0x02, 4096);
            default:
                return Samples(0x00, 16384);
        }

        (int, int, int) Samples(int first, int countsPerG)
        {
            return (Sample(first), Sample(first + 2), Sample(first + 4));

            int Sample(int register) => (short)(sensor.ReadRegister((byte)register)
                | (sensor.ReadRegister((byte)(register + 1)) << 8)) * 1000 / countsPerG;
        }
    }
}
