// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.External;

/// <summary>Two GPIO pins that firmware drives as an I²C bus.</summary>
/// <param name="ClockPort">GPIO port (0-5) of the SCL pin.</param>
/// <param name="ClockBit">Pin number (0-15) of SCL within its port.</param>
/// <param name="DataPort">GPIO port (0-5) of the SDA pin.</param>
/// <param name="DataBit">Pin number (0-15) of SDA within its port.</param>
public readonly record struct I2cPins(int ClockPort, int ClockBit, int DataPort, int DataBit)
{
    /// <summary>Whether both pins exist and differ.</summary>
    internal bool IsValid => ClockPort is >= 0 and <= 5 && DataPort is >= 0 and <= 5
        && ClockBit is >= 0 and <= 15 && DataBit is >= 0 and <= 15
        && (ClockPort != DataPort || ClockBit != DataBit);
}
