// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices.Profiles;

/// <summary>Port D pins connected to a 1 KiB serial EEPROM.</summary>
public sealed record EepromProfile
{
    /// <summary>Clock bit on port D.</summary>
    public required int Clock { get; init; }

    /// <summary>Bidirectional data bit on port D.</summary>
    public required int Data { get; init; }
}
