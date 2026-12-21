// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// The chip a board is built around. It selects the machine and which wiring a
/// profile may use; the cartridge type is a separate property of the board.
/// </summary>
public enum ChipFamily
{
    /// <summary>GPL951xx, profiles in <c>gpl951xx/</c>.</summary>
    Gpl951xx,

    /// <summary>GPL162xx, profiles in <c>gpl162xx/</c>.</summary>
    Gpl162xx
}
