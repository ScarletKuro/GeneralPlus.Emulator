// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>One property that identifies a card, such as its series or item type.</summary>
public sealed class BarcodeField
{
    /// <summary>Display name of the property.</summary>
    public string Name { get; init; } = "";

    /// <summary>The property's values, in the order they are numbered.</summary>
    public string[] Options { get; init; } = [];

    /// <summary>Distance between the card numbers of neighbouring options.</summary>
    public int Step { get; init; } = 1;

    /// <summary>
    /// Name of an earlier property that rotates this one's numbering: each of its
    /// options starts the count one option later. Null when numbering is plain.
    /// </summary>
    public string? RotatedBy { get; init; }
}
