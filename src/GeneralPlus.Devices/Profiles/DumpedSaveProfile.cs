// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Devices.Profiles;

/// <summary>
/// Where the identified ROM image holds the save of the device it was read from. A game
/// opened without a save starts with these flash sectors erased, so its firmware sets up
/// a new device instead of continuing somebody else's. The image itself never changes.
/// </summary>
public sealed class DumpedSaveProfile
{
    private const int SectorSize = 4096;

    /// <summary>First byte of the save in the flash; a multiple of the 4 KiB sector size.</summary>
    public int Offset { get; init; }

    /// <summary>Bytes the save occupies; a multiple of the sector size.</summary>
    public int Length { get; init; }

    /// <summary>Checks that the area consists of whole sectors.</summary>
    /// <exception cref="InvalidDataException">It does not.</exception>
    internal void Validate()
    {
        if (Offset < 0 || Length <= 0 || Offset % SectorSize != 0 || Length % SectorSize != 0)
        {
            throw new InvalidDataException("A dumped save must cover whole 4 KiB flash sectors.");
        }
    }
}
