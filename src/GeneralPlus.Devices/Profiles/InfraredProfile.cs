// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>The GPIO pins of an infrared LED and of a receiver that pulls its pin low while it detects light.</summary>
public sealed record InfraredProfile
{
    /// <summary>The pin that drives the LED.</summary>
    public required PinProfile Led { get; init; }

    /// <summary>The pin that reads the receiver.</summary>
    public required PinProfile Receiver { get; init; }

    internal bool IsValid => Led.IsValid && Receiver.IsValid && Led != Receiver;
}
