// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.External;

/// <summary>Which motion sensor a board carries and how the chip reaches it.</summary>
/// <param name="Model">The sensor.</param>
/// <param name="Address">Its 7-bit I²C address.</param>
/// <param name="Pins">The GPIO pins firmware drives as the bus, or null when the sensor is on the chip's I²C controller.</param>
public readonly record struct MotionSensorWiring(MotionSensorModel Model, byte Address, I2cPins? Pins);
