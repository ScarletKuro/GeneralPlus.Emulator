// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>An NFC reader on the external SPI bus, with a slot that cards are slashed through.</summary>
public sealed class NfcReaderProfile
{
    /// <summary>Label of the reader's cards.</summary>
    public string Name { get; init; } = "Card";

    /// <summary>GPIO output the firmware selects the reader with.</summary>
    public InputSignal ChipSelect { get; init; } = null!;

    /// <summary>The contact a card closes while it is in the slot.</summary>
    public InputSignal Contact { get; init; } = null!;

    /// <summary>The cards the game knows.</summary>
    public NfcCardProfile[] Cards { get; init; } = [];

    /// <summary>What the cards can be filtered by, in the order the cards introduce them.</summary>
    public IEnumerable<string> Kinds => Cards.Select(card => card.Kind).Distinct();

    /// <summary>The card with this number, or null.</summary>
    public NfcCardProfile? Card(int number)
    {
        return Array.Find(Cards, card => card.Number == number);
    }

    /// <summary>Lists the cards to choose from: those that came with the device first.</summary>
    /// <param name="search">Part of either name; blank for every card.</param>
    /// <param name="kind">One of <see cref="Kinds"/>, or null for all.</param>
    public IReadOnlyList<NfcCardProfile> Find(string? search, string? kind)
    {
        string text = search?.Trim() ?? "";
        return [.. Cards.Where(card => (kind is null || card.Kind == kind)
            && (card.Name.Contains(text, StringComparison.OrdinalIgnoreCase)
                || card.PrintedName.Contains(text, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(card => card.Included)];
    }

    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(Name) || ChipSelect is null || Contact is null || Cards is not { Length: > 0 }
            || Cards.Any(card => card is null || card.Number is < 1 or > byte.MaxValue
                || string.IsNullOrWhiteSpace(card.Name) || string.IsNullOrWhiteSpace(card.Kind) || card.PrintedName is null)
            || Cards.DistinctBy(card => card.Number).Count() != Cards.Length)
        {
            throw new InvalidDataException("An NFC reader needs a name, a chip select, a contact and cards with a name, a kind and their own number of 1-255.");
        }
        ChipSelect.Validate();
        Contact.Validate();
        if (ChipSelect is not { Type: "gpio", ActiveLow: true } || Contact.Type != "gpio")
        {
            throw new InvalidDataException("An NFC reader needs an active-low GPIO chip select and a GPIO contact.");
        }
    }
}
