// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;

namespace GeneralPlus.Devices.Profiles;

/// <summary>A GPIO pin of a GPL162xx board that is wired to something other than a control.</summary>
public sealed record PinProfile
{
    /// <summary>GPIO port letter, A through D.</summary>
    public required string Port { get; init; }

    /// <summary>Bit on the port.</summary>
    public required int Bit { get; init; }

    /// <summary>The pin as the chip numbers it.</summary>
    internal PortPin Pin => new(Port[0] - 'A', Bit);

    internal bool IsValid => this is { Port: "A" or "B" or "C" or "D", Bit: >= 0 and < 16 };
}
