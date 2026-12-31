// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>One card of a <see cref="BarcodeSetProfile"/>.</summary>
public sealed class BarcodeCardProfile
{
    /// <summary>The number its barcode holds.</summary>
    public int Number { get; init; }

    /// <summary>What the item is called in this set, such as <c>Helm</c>; empty for a card that stands alone.</summary>
    public string Name { get; init; } = "";

    /// <summary>What the card adds to each of the reader's stats.</summary>
    public int[] Stats { get; init; } = [];

    /// <summary>The stats in a line, in the reader's order.</summary>
    public string StatLine => string.Join(" / ", Stats);

    /// <summary>What it adds instead in the age its set is from.</summary>
    public int[] OwnAgeStats { get; init; } = [];
}
