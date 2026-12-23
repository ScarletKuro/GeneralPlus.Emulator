// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A card for an <see cref="NfcReaderProfile"/>.</summary>
public sealed class NfcCardProfile
{
    /// <summary>The number the card holds.</summary>
    public int Number { get; init; }

    /// <summary>English name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Name printed on the card, when it is another one.</summary>
    public string PrintedName { get; init; } = "";

    /// <summary>The group the card belongs to.</summary>
    public string Kind { get; init; } = "";

    /// <summary>Whether the card came with the device.</summary>
    public bool Included { get; init; }
}
