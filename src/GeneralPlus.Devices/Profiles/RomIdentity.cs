// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Devices.Profiles;

/// <summary>What tells a ROM's board apart, kept without the ROM itself.</summary>
/// <param name="Header">The boot header's cartridge kind, or null without one.</param>
/// <param name="Sha1">The original dump's SHA-1.</param>
/// <param name="StartsAsParallelRom">Whether its vectors could start a parallel ROM.</param>
public sealed record RomIdentity(CartridgeHeader? Header, string Sha1, bool StartsAsParallelRom)
{
    /// <summary>Looks at a dump once, for any number of identifications.</summary>
    public static RomIdentity Of(RomImage game)
    {
        return new RomIdentity(CartridgeFile.DetectHeader(game.Contents), game.Fingerprint.Sha1, Gpl162xx.CanStartFrom(game.Contents));
    }
}
