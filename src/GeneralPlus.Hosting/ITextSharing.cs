// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Hosting;

/// <summary>Passes a text, such as a link code, between the emulator and the player's other apps.</summary>
public interface ITextSharing
{
    /// <summary>Whether <see cref="ShareAsync"/> can offer the player's other apps.</summary>
    bool CanShare { get; }

    /// <summary>Whether <see cref="PasteAsync"/> can read the clipboard.</summary>
    bool CanPaste { get; }

    /// <summary>Puts a text on the clipboard; false when that is not allowed.</summary>
    Task<bool> CopyAsync(string text);

    /// <summary>Lets the player send a text with another app; false when that did not work. Changing one's mind is no failure.</summary>
    Task<bool> ShareAsync(string text);

    /// <summary>The clipboard's text, or null when there is none or reading it is not allowed.</summary>
    Task<string?> PasteAsync();
}
