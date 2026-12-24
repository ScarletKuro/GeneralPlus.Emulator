// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Hosting;

// Importing a save, and the one it replaces.
public sealed partial class LocalSession
{
    // Neither is a .sav file, which would be taken for the game's save.
    private const string PreviousExtension = ".bak";
    private const string PendingExtension = ".bak.new";

    private string PreviousSavePath => _savePath + PreviousExtension;

    /// <summary>Whether the save that the last import replaced is kept.</summary>
    public bool HasPreviousSave => File.Exists(PreviousSavePath);

    /// <summary>The save the last import replaced, or null when there is none.</summary>
    public byte[]? LoadPreviousSave()
    {
        return HasPreviousSave ? File.ReadAllBytes(PreviousSavePath) : null;
    }

    /// <summary>
    /// Stores an imported save in place of the running session's, which becomes the previous save.
    /// </summary>
    /// <remarks>
    /// The import may be the previous save itself, so that is replaced last. Until then the running
    /// session waits in a third file: stopped at any point, every save is still on disk, and
    /// <see cref="FinishImport"/> tells from the files how far it came.
    /// </remarks>
    private void Import(LocalSession? replaced)
    {
        if (replaced is null)
        {
            Save();
            return;
        }
        string pending = _savePath + PendingExtension;
        byte[] running = replaced.Save();
        try
        {
            AtomicFile.Write(pending, running);
            // Saved anew: the import may come from a session that was started another way.
            Save();
            File.Move(pending, PreviousSavePath, overwrite: true);
        }
        catch (Exception)
        {
            // The import is off: the running session goes on, with its own save.
            Store(running);
            File.Delete(pending);
            throw;
        }
    }

    // Completes an import that was interrupted, or drops one that had not replaced the save yet.
    private static void FinishImport(string savePath)
    {
        string pending = savePath + PendingExtension;
        if (!File.Exists(pending))
        {
            return;
        }
        if (File.Exists(savePath) && File.ReadAllBytes(savePath).AsSpan().SequenceEqual(File.ReadAllBytes(pending)))
        {
            File.Delete(pending);
            return;
        }
        File.Move(pending, savePath + PreviousExtension, overwrite: true);
    }
}
