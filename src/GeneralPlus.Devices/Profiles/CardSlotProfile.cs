// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>Removable serial flash on the external SPI bus.</summary>
public sealed record CardSlotProfile
{
    /// <summary>Label shown by card controls.</summary>
    public string Name { get; init; } = "Expansion card";
    /// <summary>GPIO output driven by firmware to select the card.</summary>
    public required InputSignal ChipSelect { get; init; }
    /// <summary>Header texts that identify this slot's card images; at least one.</summary>
    public IReadOnlyList<CardSignature> Signatures { get; init; } = [];
}
