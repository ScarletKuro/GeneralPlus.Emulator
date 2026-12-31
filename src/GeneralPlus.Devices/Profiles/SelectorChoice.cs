// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>One accessory identity a <see cref="SelectorProfile"/> offers.</summary>
public sealed class SelectorChoice
{
    /// <summary>Name shown for the accessory.</summary>
    public string Name { get; init; } = "";

    /// <summary>
    /// Contact pattern asserted on the selector pins, bit <c>n</c> driving pin
    /// <c>n</c>; zero means no accessory.
    /// </summary>
    public int Value { get; init; }

    /// <summary>Optional second line describing the accessory, such as what it unlocks.</summary>
    public string? Detail { get; init; }

    /// <summary>Optional colour of the accessory, as <c>#RRGGBB</c>, used to draw it.</summary>
    public string? Color { get; init; }

    /// <summary>Optional shape of the accessory, where it differs from the selector's <see cref="SelectorProfile.Shape"/>.</summary>
    public string? Shape { get; init; }
}
