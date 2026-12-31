// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A slot that reads the barcode of a card swiped through it, on one pin, and the cards the game knows.</summary>
public sealed class BarcodeReaderProfile
{
    internal const int WideNarrowBits = 6;

    /// <summary>Display name of the cards; defaults to <c>Card</c>.</summary>
    public string Name { get; init; } = "Card";

    /// <summary>The code printed on the cards.</summary>
    public BarcodeSymbology Symbology { get; init; }

    /// <summary>Largest number the printed code can hold.</summary>
    public int LargestCard => Symbology == BarcodeSymbology.WideNarrow ? (2 << WideNarrowBits) - 1 : 9999;

    /// <summary>The reader's output, active over a dark bar.</summary>
    public InputSignal Signal { get; init; } = null!;

    /// <summary>The output with which the program switches the reader on, or null for one that is always on.</summary>
    public InputSignal? Enable { get; init; }

    /// <summary>When the game takes a card, shown beside the choice; may be empty.</summary>
    public string Note { get; init; } = "";

    /// <summary>What the cards of a set are, in the order each set lists them; empty when every card stands alone.</summary>
    public string[] Items { get; init; } = [];

    /// <summary>What the numbers of a card count, such as attack; may be empty.</summary>
    public string[] Stats { get; init; } = [];

    /// <summary>The groups that sets belong to, in the order they are offered.</summary>
    public BarcodeKindProfile[] Kinds { get; init; } = [];

    /// <summary>The cards, in sets that belong together; a card that stands alone is a set of one and has its name.</summary>
    public BarcodeSetProfile[] Sets { get; init; } = [];

    /// <summary>The ages the sets are from, in the order the sets introduce them.</summary>
    public IEnumerable<string> Ages => Sets.Select(set => set.Age).Where(age => age.Length != 0).Distinct();

    /// <summary>Whether a card has this number.</summary>
    public bool HasCard(int number)
    {
        return Array.Exists(Sets, set => Array.Exists(set.Cards, card => card.Number == number));
    }

    /// <summary>The group of a set.</summary>
    public BarcodeKindProfile KindOf(BarcodeSetProfile set)
    {
        return Array.Find(Kinds, kind => kind.Name == set.Kind)!;
    }

    /// <summary>Lists the sets to choose from.</summary>
    /// <param name="search">Part of the full name of one of the set's cards, or its number; blank for every set.</param>
    /// <param name="kind">Name of one of <see cref="Kinds"/>, or null for all.</param>
    /// <param name="age">One of <see cref="Ages"/>, or null for all.</param>
    public IReadOnlyList<BarcodeSetProfile> Find(string search, string? kind, string? age)
    {
        return [.. Sets.Where(set => (kind is null || set.Kind == kind) && (age is null || set.Age == age)
            && Array.Exists(set.Cards, card => set.Matches(card, search)))];
    }

    /// <summary>What one card adds, elsewhere and in its set's own age; empty without stats.</summary>
    public string DescribeCard(BarcodeSetProfile set, BarcodeCardProfile card)
    {
        return StatText(set.Age, [card]);
    }

    /// <summary>What the cards of a set add together, and the power a full set gives; empty without either, and for a card that stands alone.</summary>
    public string DescribeSet(BarcodeSetProfile set)
    {
        if (Items.Length == 0)
        {
            return "";
        }
        return string.Join(" · ", new[] { StatText(set.Age, set.Cards), KindOf(set).Power }.Where(text => text.Length != 0));
    }

    private string StatText(string age, BarcodeCardProfile[] cards)
    {
        string text = string.Join(", ", Stats.Select((name, stat) => $"{name} {cards.Sum(card => card.Stats[stat])}"));
        if (Stats.Length == 0 || age.Length == 0)
        {
            return text;
        }
        return $"{text} ({age} age: {string.Join(", ", Stats.Select((_, stat) => cards.Sum(card => card.OwnAgeStats[stat])))})";
    }

    internal void Validate()
    {
        if (Signal is null || string.IsNullOrWhiteSpace(Name) || Note is null || Items is null || Stats is null || !Enum.IsDefined(Symbology)
            || Items.Concat(Stats).Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("A barcode reader needs a name, a signal, a known symbology and names for the items of a set.");
        }
        Signal.Validate();
        Enable?.Validate();
        if (Signal.Type != "gpio" || Enable is not (null or { Type: "gpio" }))
        {
            throw new InvalidDataException("A barcode reader's signal and enable must be GPIO pins.");
        }
        if (Kinds is not { Length: > 0 } || Kinds.Any(kind => kind is not { Power: not null } || string.IsNullOrWhiteSpace(kind.Name) || !kind.HasColor)
            || Kinds.DistinctBy(kind => kind.Name).Count() != Kinds.Length)
        {
            throw new InvalidDataException("A barcode reader needs differently named kinds, each with a #RRGGBB color.");
        }
        if (Sets is not { Length: > 0 } || !Array.TrueForAll(Sets, IsComplete))
        {
            throw new InvalidDataException("Each barcode set needs a name, one of the reader's kinds, and one named card per item with every stat, or a single unnamed card without items.");
        }
        if (Sets.SelectMany(set => set.Cards).DistinctBy(card => card.Number).Count() != Sets.Sum(set => set.Cards.Length))
        {
            throw new InvalidDataException("Each barcode card needs its own number.");
        }
    }

    private bool IsComplete(BarcodeSetProfile set)
    {
        return set is { Age: not null, Cards: not null } && !string.IsNullOrWhiteSpace(set.Name)
            && Array.Exists(Kinds, kind => kind.Name == set.Kind)
            && set.Cards.Length == Math.Max(1, Items.Length)
            && Array.TrueForAll(set.Cards, card => card is { Number: >= 1 } && card.Number <= LargestCard && card.Name is not null
                && string.IsNullOrWhiteSpace(card.Name) == (Items.Length == 0)
                && card.Stats?.Length == Stats.Length && card.OwnAgeStats?.Length == (set.Age.Length == 0 ? 0 : Stats.Length));
    }
}
