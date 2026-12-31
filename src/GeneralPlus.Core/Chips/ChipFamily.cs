// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips;

/// <summary>
/// The chip a board is built around. It selects the machine, how a cartridge boots and which
/// wiring a profile may use; the cartridge's storage is a separate property of the board.
/// </summary>
public enum ChipFamily
{
    /// <summary>GPL951xx, implemented by <see cref="Gpl951.Gpl951xx"/>.</summary>
    Gpl951xx,

    /// <summary>GPL162xx, implemented by <see cref="Gpl162.Gpl162xx"/>.</summary>
    Gpl162xx
}
