// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text.Json;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Diagnostics;

/// <summary>
/// The boards the developer tools assume for ROMs that no profile lists, so that unsupported games
/// can be looked at. Players choose the device themselves.
/// </summary>
internal static class DefaultBoards
{
    /// <summary>The usual board for a ROM's chip and storage.</summary>
    /// <param name="catalog">The installed profiles.</param>
    /// <param name="game">The original dump.</param>
    /// <param name="hasBootRom">Whether the reference BIOS starts it.</param>
    /// <exception cref="InvalidDataException">The catalog has no such profile.</exception>
    public static HandheldControls For(DeviceProfileCatalog catalog, RomIdentity game, bool hasBootRom)
    {
        // Without a header, a dump the BIOS does not start can only be a parallel ROM, if it could start.
        CartridgeHeader kind = game.Header ?? (!hasBootRom && game.StartsAsParallelRom
            ? new CartridgeHeader(ChipFamily.Gpl162xx, CartridgeFormat.Rom)
            : new CartridgeHeader(ChipFamily.Gpl951xx, CartridgeFormat.Spi));
        string id = Load()[$"{kind.Family}/{kind.Format}"];
        return catalog.Profiles.FirstOrDefault(profile => profile.Id == id && profile.Takes(kind))
            ?? throw new InvalidDataException($"No device profile lists this ROM, and the default board '{id}' is not installed. Choose a profile with --profile.");
    }

    private static Dictionary<string, string> Load()
    {
        using Stream boards = typeof(DefaultBoards).Assembly.GetManifestResourceStream("default-boards.json")!;
        return JsonSerializer.Deserialize(boards, DiagnosticJsonContext.Default.DictionaryStringString)!;
    }
}
