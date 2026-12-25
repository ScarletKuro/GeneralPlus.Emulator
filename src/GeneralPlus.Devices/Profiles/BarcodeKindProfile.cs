// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A group of card sets for a <see cref="BarcodeReaderProfile"/>, such as a guild.</summary>
public sealed class BarcodeKindProfile
{
    /// <summary>Display name.</summary>
    public string Name { get; init; } = "";

    /// <summary>The color that marks the group's sets, as <c>#RRGGBB</c>.</summary>
    public string Color { get; init; } = "";

    /// <summary>What a complete set of this group gives; may be empty.</summary>
    public string Power { get; init; } = "";

    internal bool HasColor => Color is { Length: 7 } && Color[0] == '#' && Color.AsSpan(1).IndexOfAnyExcept("0123456789ABCDEFabcdef") < 0;
}
