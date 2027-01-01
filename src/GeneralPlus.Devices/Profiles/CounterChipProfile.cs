// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices.Profiles;

/// <summary>A chip on the board that counts for the firmware, such as the position in its list of games.</summary>
public sealed record CounterChipProfile
{
    /// <summary>The data pin, which both sides drive.</summary>
    public required PinProfile Data { get; init; }

    /// <summary>The clock pin.</summary>
    public required PinProfile Clock { get; init; }

    /// <summary>The pin on which the chip follows the clock.</summary>
    public required PinProfile Ready { get; init; }

    internal IEnumerable<PinProfile> Pins => [Data, Clock, Ready];
}
