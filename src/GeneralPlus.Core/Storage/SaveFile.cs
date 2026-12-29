// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Storage;

/// <summary>What holds for the save files of every chip family.</summary>
public static class SaveFile
{
    /// <summary>The most bytes a save can have, with every sector of the largest flash changed. Hosts refuse larger files.</summary>
    public static long MaximumSize { get; } = Math.Max(SaveContainer.MaximumSize, Gpl162xxSession.MaximumSaveSize);
}
