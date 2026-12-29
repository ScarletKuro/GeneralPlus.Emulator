// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Storage;

/// <summary>A machine with its cartridge, and the save containers that keep both its storage and running state. Hosts store them.</summary>
public interface ICartridgeSession
{
    /// <summary>The emulated machine, with the saved storage already loaded. Unless its checkpoint is restored, reset it to start from that.</summary>
    IMachine Machine { get; }

    /// <summary>Why the last <see cref="RestoreSession"/> failed; null if it succeeded or had no checkpoint.</summary>
    string? LastRestoreError { get; }

    /// <summary>Resumes the machine from the checkpoint of the save it was opened with, if there is one.</summary>
    /// <returns>Whether the checkpoint was restored.</returns>
    bool RestoreSession();

    /// <summary>Copies storage and the running machine, to encode as a save container while the machine runs on.</summary>
    /// <param name="hostSeconds">Host time in Unix seconds, kept by boards with a real-time clock; null records none, so a later load counts no time away.</param>
    SaveCapture CaptureSave(long? hostSeconds);

    /// <summary>Captures and encodes a save container at once.</summary>
    /// <param name="hostSeconds">Host time in Unix seconds, kept by boards with a real-time clock; null records none, so a later load counts no time away.</param>
    byte[] CreateSaveContainer(long? hostSeconds);
}
