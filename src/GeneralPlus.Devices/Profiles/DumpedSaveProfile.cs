// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// Where identified ROM images hold the save of the device they were read from. A game
/// opened without a save starts with these flash sectors erased, so its firmware sets up
/// a new device instead of continuing somebody else's. The images themselves never change.
/// </summary>
public sealed class DumpedSaveProfile
{
    private const int SectorSize = 4096;

    /// <summary>
    /// The images this applies to, out of those the profile identifies; empty for all of them.
    /// Versions of a game may keep their save elsewhere, or have been read from an unused device.
    /// </summary>
    public string[] RomSha1 { get; init; } = [];

    /// <summary>First byte of the save in the flash; a multiple of the 4 KiB sector size.</summary>
    public int Offset { get; init; }

    /// <summary>Bytes the save occupies; a multiple of the sector size.</summary>
    public int Length { get; init; }

    /// <summary>Checks that the area consists of whole sectors and belongs to images of the profile.</summary>
    /// <param name="identified">SHA1 hashes of the images the profile identifies.</param>
    /// <exception cref="InvalidDataException">It does not.</exception>
    internal void Validate(string[] identified)
    {
        if (RomSha1 is null || RomSha1.Any(hash => !identified.Contains(hash, StringComparer.OrdinalIgnoreCase)))
        {
            throw new InvalidDataException("A dumped save can only name images from the profile's own romSha1.");
        }
        if (Offset < 0 || Length <= 0 || Offset % SectorSize != 0 || Length % SectorSize != 0)
        {
            throw new InvalidDataException("A dumped save must cover whole 4 KiB flash sectors.");
        }
    }
}
