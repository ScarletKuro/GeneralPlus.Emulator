// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Storage;

/// <summary>A machine with its cartridge, and the save container that keeps both its storage and running state.</summary>
public interface ICartridgeSession
{
    /// <summary>The emulated machine, with the saved storage already loaded.</summary>
    IMachine Machine { get; }

    /// <summary>Why the last <see cref="RestoreSession"/> failed; null if it succeeded or had no checkpoint.</summary>
    string? LastRestoreError { get; }

    /// <summary>Resumes the machine from the checkpoint stored in the save, if there is one.</summary>
    /// <returns>Whether the checkpoint was restored.</returns>
    bool RestoreSession();

    /// <summary>Captures storage and the running machine as a save container, for hosts that store saves themselves.</summary>
    /// <param name="hostSeconds">Host time in Unix seconds, kept by boards with a real-time clock.</param>
    byte[] CreateSaveContainer(long hostSeconds);

    /// <summary>Writes the same container to the session's save file; does nothing without one.</summary>
    /// <param name="hostSeconds">Host time in Unix seconds, kept by boards with a real-time clock.</param>
    void SaveSession(long hostSeconds);
}
