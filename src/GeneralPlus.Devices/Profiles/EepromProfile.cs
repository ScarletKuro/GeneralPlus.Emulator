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

    /// <summary>Capacity in bytes: 256, 512, 1024 or 2048.</summary>
    public int Size { get; init; } = 1024;

    /// <summary>
    /// What the factory wrote at the start of the chip, in hexadecimal, for a game that does not
    /// prepare an erased chip by itself; the rest is erased.
    /// </summary>
    public string FactoryContents { get; init; } = "";

    /// <summary>The contents of a new device's chip.</summary>
    internal byte[] NewContents()
    {
        var contents = new byte[Size];
        Array.Fill(contents, (byte)0xff);
        Convert.FromHexString(FactoryContents).CopyTo(contents, 0);
        return contents;
    }

    internal void ValidateFactoryContents()
    {
        if (FactoryContents is null || FactoryContents.Length % 2 != 0 || FactoryContents.Length > Size * 2 || !FactoryContents.All(char.IsAsciiHexDigit))
        {
            throw new InvalidDataException("The EEPROM's factory contents must be hexadecimal bytes that fit it.");
        }
    }
}
