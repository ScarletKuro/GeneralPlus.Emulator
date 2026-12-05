// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A motion sensor attached through I²C bit-banged on two GPIO pins.</summary>
public sealed record MotionProfile
{
    /// <summary>Sensor model; only <c>sh3001</c> is supported.</summary>
    public string Sensor { get; init; } = "sh3001";
    /// <summary>The raw GPIO pin carrying the I²C clock; requires <c>activeLow: false</c>.</summary>
    public InputSignal Clock { get; init; } = null!;
    /// <summary>The raw GPIO pin carrying the I²C data line; requires <c>activeLow: false</c>.</summary>
    public InputSignal Data { get; init; } = null!;
    /// <summary>Seven-bit I²C address, 0x08–0x77; defaults to 0x36 (54).</summary>
    public byte Address { get; init; } = 0x36;
}
