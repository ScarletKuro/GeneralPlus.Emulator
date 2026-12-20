// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl951xx;

/// <summary>How the machine reaches the game's startup code after reset.</summary>
public enum BootMode
{
    /// <summary>Execute a supplied 8192-byte vendor boot ROM mapped at 0x8000, as the hardware does.</summary>
    ReferenceRom,

    /// <summary>
    /// Validate the SPI flash boot header and enter its startup code directly,
    /// without vendor boot ROM bytes.
    /// </summary>
    Independent
}
