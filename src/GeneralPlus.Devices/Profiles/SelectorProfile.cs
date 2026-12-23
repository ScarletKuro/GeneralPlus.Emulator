// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A removable accessory identified by static GPIO contacts; the selected
/// contacts become input defaults and survive CPU resets.
/// </summary>
public sealed class SelectorProfile
{
    /// <summary>Display name of the accessory slot; defaults to <c>Accessory</c>.</summary>
    public string Name { get; init; } = "Accessory";
    /// <summary>Up to four GPIO identity contacts, least significant bit first.</summary>
    public InputSignal[] Pins { get; init; } = [];
    /// <summary>Choices with distinct values that fit the pins, up to one per contact pattern; the first must use value zero.</summary>
    public SelectorChoice[] Choices { get; init; } = [];
    /// <summary>Optional quadrature encoder that reads how far the accessory is pushed in, up to its <see cref="RotaryProfile.MaximumPosition"/>.</summary>
    public RotaryProfile? Encoder { get; init; }
    /// <summary>
    /// Optional button whose press puts a switch with two positions back to its first, as a
    /// catch springs a lid open.
    /// </summary>
    public string? ReleasedBy { get; init; }
}
