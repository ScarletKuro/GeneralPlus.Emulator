// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A quadrature crank turned with the left and right direction inputs.</summary>
public sealed class RotaryProfile
{
    /// <summary>The encoder's two GPIO contacts, least significant phase bit first.</summary>
    public InputSignal[] Pins { get; init; } = [];
    /// <summary>Encoder edges per second of emulated time while turning, 1–48000; defaults to 120.</summary>
    public int TransitionsPerSecond { get; init; } = 120;
}
