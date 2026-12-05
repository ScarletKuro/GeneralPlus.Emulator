// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>One accessory identity a <see cref="SelectorProfile"/> offers.</summary>
public sealed class SelectorChoice
{
    /// <summary>Name shown in the accessory dropdown.</summary>
    public string Name { get; init; } = "";
    /// <summary>
    /// Contact pattern asserted on the selector pins, bit <c>n</c> driving pin
    /// <c>n</c>; zero means no accessory.
    /// </summary>
    public int Value { get; init; }
}
