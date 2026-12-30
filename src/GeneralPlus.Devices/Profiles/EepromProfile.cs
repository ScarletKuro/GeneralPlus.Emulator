// SPDX-License-Identifier: GPL-2.0-or-later

namespace GeneralPlus.Devices.Profiles;

/// <summary>A serial EEPROM and the port pins it is wired to.</summary>
public sealed record EepromProfile
{
    /// <summary>GPIO port of both pins.</summary>
    public string Port { get; init; } = "D";

    /// <summary>Clock bit on the port.</summary>
    public required int Clock { get; init; }

    /// <summary>Bidirectional data bit on the port.</summary>
    public required int Data { get; init; }

    /// <summary>Capacity in bytes: 512, 1024 or 2048.</summary>
    public int Size { get; init; } = 1024;
}
