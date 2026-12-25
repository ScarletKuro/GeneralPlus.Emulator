// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A slot that reads the barcode of a card swiped through it, on one pin, and the cards the game knows.</summary>
public sealed class BarcodeReaderProfile
{
    /// <summary>Largest number the printed four-digit code can hold.</summary>
    public const int LargestCard = 9999;

    /// <summary>Display name of the cards; defaults to <c>Card</c>.</summary>
    public string Name { get; init; } = "Card";

    /// <summary>The reader's output, active over a dark bar.</summary>
    public InputSignal Signal { get; init; } = null!;

    /// <summary>What the cards of a set are, in the order each set lists them.</summary>
    public string[] Items { get; init; } = [];

    /// <summary>What the numbers of a card count, such as attack; may be empty.</summary>
    public string[] Stats { get; init; } = [];

    /// <summary>The groups that sets belong to, in the order they are offered.</summary>
    public BarcodeKindProfile[] Kinds { get; init; } = [];

    /// <summary>The cards, in sets that belong together.</summary>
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
    /// <param name="search">Part of the full name of one of the set's cards; blank for every set.</param>
    /// <param name="kind">Name of one of <see cref="Kinds"/>, or null for all.</param>
    /// <param name="age">One of <see cref="Ages"/>, or null for all.</param>
    public IReadOnlyList<BarcodeSetProfile> Find(string? search, string? kind, string? age)
    {
        string text = search?.Trim() ?? "";
        return [.. Sets.Where(set => (kind is null || set.Kind == kind) && (age is null || set.Age == age)
            && Array.Exists(set.Cards, card => set.FullName(card).Contains(text, StringComparison.OrdinalIgnoreCase)))];
    }

    /// <summary>What a whole set adds, in its own age and elsewhere, and the power it gives.</summary>
    public string Describe(BarcodeSetProfile set)
    {
        string power = KindOf(set).Power;
        if (Stats.Length == 0)
        {
            return power;
        }
        string Total(Func<BarcodeCardProfile, int[]> stats) => string.Join(" / ",
            Stats.Select((_, stat) => set.Cards.Sum(card => stats(card)[stat])));
        string total = $"{string.Join(" / ", Stats)}: {Total(card => card.Stats)}";
        if (set.Age.Length != 0)
        {
            total += $", in the {set.Age} age {Total(card => card.OwnAgeStats)}";
        }
        return power.Length == 0 ? total : $"{power} · {total}";
    }

    internal void Validate()
    {
        if (Signal is null || string.IsNullOrWhiteSpace(Name) || Items is not { Length: > 0 } || Stats is null
            || Items.Concat(Stats).Any(string.IsNullOrWhiteSpace))
        {
            throw new InvalidDataException("A barcode reader needs a name, a signal and names for the items of a set.");
        }
        Signal.Validate();
        if (Signal.Type != "gpio")
        {
            throw new InvalidDataException("A barcode reader needs a GPIO signal.");
        }
        if (Kinds is not { Length: > 0 } || Kinds.Any(kind => kind is not { Power: not null } || string.IsNullOrWhiteSpace(kind.Name) || !kind.HasColor)
            || Kinds.DistinctBy(kind => kind.Name).Count() != Kinds.Length)
        {
            throw new InvalidDataException("A barcode reader needs differently named kinds, each with a #RRGGBB color.");
        }
        if (Sets is not { Length: > 0 } || !Array.TrueForAll(Sets, IsComplete))
        {
            throw new InvalidDataException("Each barcode set needs a name, one of the reader's kinds, and one named card per item with every stat.");
        }
        if (Sets.SelectMany(set => set.Cards).DistinctBy(card => card.Number).Count() != Sets.Length * Items.Length)
        {
            throw new InvalidDataException("Each barcode card needs its own number.");
        }
    }

    private bool IsComplete(BarcodeSetProfile set)
    {
        return set is { Age: not null, Cards: not null } && !string.IsNullOrWhiteSpace(set.Name)
            && Array.Exists(Kinds, kind => kind.Name == set.Kind)
            && set.Cards.Length == Items.Length
            && Array.TrueForAll(set.Cards, card => card is { Number: >= 1 and <= LargestCard } && !string.IsNullOrWhiteSpace(card.Name)
                && card.Stats?.Length == Stats.Length && card.OwnAgeStats?.Length == (set.Age.Length == 0 ? 0 : Stats.Length));
    }
}
