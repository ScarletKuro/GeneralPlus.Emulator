// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;

namespace GeneralPlus.Devices.Profiles;

/// <summary>Cards for a <see cref="BarcodeReaderProfile"/> that belong together.</summary>
public sealed class BarcodeSetProfile
{
    /// <summary>The name its cards share, as it follows "of", such as <c>the Tortoise</c>.</summary>
    public string Name { get; init; } = "";

    /// <summary>Name of the <see cref="BarcodeKindProfile"/> the set belongs to.</summary>
    public string Kind { get; init; } = "";

    /// <summary>The age the set is from, where its cards are stronger; empty when it has none.</summary>
    public string Age { get; init; } = "";

    /// <summary>One card per item of the reader, or a single one without items.</summary>
    public BarcodeCardProfile[] Cards { get; init; } = [];

    /// <summary>The set's name on its own.</summary>
    public string Title => char.ToUpperInvariant(Name[0]) + Name[1..];

    /// <summary>The whole name of one of its cards.</summary>
    public string FullName(BarcodeCardProfile card)
    {
        return card.Name.Length == 0 ? Title : $"{card.Name} of {Name}";
    }

    /// <summary>Whether a search asks for one of its cards.</summary>
    /// <param name="card">The card.</param>
    /// <param name="search">Part of the card's full name, or its number with or without #; blank matches.</param>
    public bool Matches(BarcodeCardProfile card, string search)
    {
        string text = search.Trim();
        return FullName(card).Contains(text, StringComparison.OrdinalIgnoreCase)
            || (int.TryParse(text.AsSpan(text.StartsWith('#') ? 1 : 0), NumberStyles.None, CultureInfo.InvariantCulture, out int number)
                && number == card.Number);
    }
}
