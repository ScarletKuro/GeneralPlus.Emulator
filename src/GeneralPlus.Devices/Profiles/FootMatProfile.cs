// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>A mat the player stands on, with a row of contacts under it and a key that leaves the game.</summary>
public sealed class FootMatProfile
{
    /// <summary>Contacts in the row.</summary>
    public const int PadCount = 12;

    /// <summary>The contacts from left to right.</summary>
    public InputSignal[] Pads { get; init; } = [];

    /// <summary>The key that returns to the main menu.</summary>
    public InputSignal Home { get; init; } = null!;

    internal void Validate()
    {
        if (Pads is not { Length: PadCount } || Home is null || Pads.Contains(null!))
        {
            throw new InvalidDataException($"A foot mat needs {PadCount} contacts and a home key.");
        }
        foreach (InputSignal signal in Pads.Append(Home))
        {
            signal.Validate();
            if (signal.Type != "gpio")
            {
                throw new InvalidDataException("A foot mat's contacts and home key must be GPIO pins.");
            }
        }
    }
}
