// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// The card chosen among those of a <see cref="BarcodeReaderProfile"/>, and the filters that list
/// the sets to choose from. While any set is listed the choice is in one of them, and is a card
/// the search finds.
/// </summary>
public sealed class BarcodeSelection
{
    private readonly BarcodeReaderProfile _reader;

    /// <summary>Chooses the reader's first card and lists every set.</summary>
    public BarcodeSelection(BarcodeReaderProfile reader)
    {
        _reader = reader;
        Set = reader.Sets[0];
        Found = reader.Sets;
    }

    /// <summary>Part of a card's full name, or its number; blank for every card.</summary>
    public string Search
    {
        get;
        set
        {
            field = value;
            Find();
        }
    } = "";

    /// <summary>Name of the only kind to list, or null for all.</summary>
    public string? Kind
    {
        get;
        set
        {
            field = value;
            Find();
        }
    }

    /// <summary>The only age to list, or null for all.</summary>
    public string? Age
    {
        get;
        set
        {
            field = value;
            Find();
        }
    }

    /// <summary>The sets the filters leave.</summary>
    public IReadOnlyList<BarcodeSetProfile> Found { get; private set; }

    /// <summary>The set of the chosen card.</summary>
    public BarcodeSetProfile Set { get; private set; }

    /// <summary>The chosen card's place in its set.</summary>
    public int Item { get; set; }

    /// <summary>The chosen card.</summary>
    public BarcodeCardProfile Card => Set.Cards[Item];

    /// <summary>The chosen card's whole name.</summary>
    public string CardName => Set.FullName(Card);

    /// <summary>Chooses a set, keeping the same item unless the search asks for another.</summary>
    public void Choose(BarcodeSetProfile set)
    {
        Set = set;
        if (!set.Matches(Card, Search))
        {
            Item = Math.Max(0, Array.FindIndex(set.Cards, card => set.Matches(card, Search)));
        }
    }

    private void Find()
    {
        Found = _reader.Find(Search, Kind, Age);
        if (Found.Count != 0)
        {
            Choose(Found.Contains(Set) ? Set : Found[0]);
        }
    }
}
