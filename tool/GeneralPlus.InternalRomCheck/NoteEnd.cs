// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.InternalRomCheck;

/// <summary>What ended a note.</summary>
internal enum NoteEnd
{
    /// <summary>The recording: the note still sounded.</summary>
    Recording,

    /// <summary>Its song, which lets it fade.</summary>
    Released,

    /// <summary>Its channel was switched off or taken by another note.</summary>
    Cut
}
