// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// A slot that reads the barcode of a card swiped through it, on one pin.
/// Cards are numbered from 1, and the fields together name every number.
/// </summary>
public sealed class BarcodeReaderProfile
{
    /// <summary>Largest number the printed four-digit code can hold.</summary>
    public const int LargestCard = 9999;

    /// <summary>Display name of the cards; defaults to <c>Card</c>.</summary>
    public string Name { get; init; } = "Card";

    /// <summary>The reader's output, active over a dark bar.</summary>
    public InputSignal Signal { get; init; } = null!;

    /// <summary>The properties that together identify a card, in the order they are offered.</summary>
    public BarcodeField[] Fields { get; init; } = [];

    /// <summary>Number of different cards.</summary>
    public int CardCount => Fields.Aggregate(1, (count, property) => count * property.Options.Length);

    /// <summary>The number of the card with the given option of each field.</summary>
    /// <param name="options">One option index per field.</param>
    public int CardNumber(IReadOnlyList<int> options)
    {
        int number = 1;
        for (int index = 0; index < Fields.Length; index++)
        {
            BarcodeField field = Fields[index];
            int position = options[index];
            if (field.RotatedBy is { } name)
            {
                int turned = options[Array.FindIndex(Fields, other => other.Name == name)];
                position = (position - turned % field.Options.Length + field.Options.Length) % field.Options.Length;
            }
            number += position * field.Step;
        }
        return number;
    }

    internal void Validate()
    {
        if (Signal is null || Fields is null || Fields.Length is < 1 or > 6 || string.IsNullOrWhiteSpace(Name)
            || Fields.Any(field => field is null || string.IsNullOrWhiteSpace(field.Name)
                || field.Step is < 1 or > LargestCard
                || field.Options is null || field.Options.Length is < 1 or > 100
                || field.Options.Any(string.IsNullOrWhiteSpace))
            || Fields.DistinctBy(field => field.Name).Count() != Fields.Length)
        {
            throw new InvalidDataException("A barcode reader needs a name, a signal and one to six differently named fields with options.");
        }
        Signal.Validate();
        if (Signal.Type != "gpio")
        {
            throw new InvalidDataException("A barcode reader needs a GPIO signal.");
        }
        for (int index = 0; index < Fields.Length; index++)
        {
            if (Fields[index].RotatedBy is { } name && !Fields.Take(index).Any(field => field.Name == name))
            {
                throw new InvalidDataException($"Barcode field '{Fields[index].Name}' is rotated by '{name}', which is not an earlier field.");
            }
        }
        if (Fields.Aggregate(1L, (count, field) => count * field.Options.Length) > LargestCard)
        {
            throw new InvalidDataException($"A barcode holds card numbers up to {LargestCard}.");
        }
        ValidateNumbering();
    }

    // Every combination of options must name its own card, without gaps.
    private void ValidateNumbering()
    {
        var used = new bool[CardCount];
        int[] options = new int[Fields.Length];
        for (int combination = 0; combination < used.Length; combination++)
        {
            int rest = combination;
            for (int field = 0; field < Fields.Length; field++)
            {
                (rest, options[field]) = Math.DivRem(rest, Fields[field].Options.Length);
            }
            int number = CardNumber(options);
            if (number > used.Length || used[number - 1])
            {
                throw new InvalidDataException($"The barcode fields do not number the {used.Length} cards from 1 without gaps.");
            }
            used[number - 1] = true;
        }
    }
}
