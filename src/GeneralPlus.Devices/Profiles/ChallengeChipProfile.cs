// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices.Profiles;

/// <summary>A chip on the board that firmware questions and that must give the right answers.</summary>
public sealed record ChallengeChipProfile
{
    /// <summary>The data pin, which both sides drive.</summary>
    public required PinProfile Data { get; init; }

    /// <summary>The clock pin.</summary>
    public required PinProfile Clock { get; init; }

    /// <summary>The two mode pins, lower first.</summary>
    public required PinProfile[] Mode { get; init; }

    internal IEnumerable<PinProfile> Pins => [Data, Clock, .. Mode];
}
