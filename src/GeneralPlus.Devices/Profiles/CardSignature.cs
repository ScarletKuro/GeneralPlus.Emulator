// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>ASCII text a card image carries at a fixed offset of its header.</summary>
public sealed record CardSignature
{
    /// <summary>Byte offset within the 4 KiB header.</summary>
    public int Offset { get; init; }
    /// <summary>The expected text, 1 to 64 ASCII characters.</summary>
    public string Text { get; init; } = "";
}
