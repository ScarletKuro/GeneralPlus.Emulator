// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// Saves taken while the game runs, encoded a slice per frame so that they do
// not hold up a frame, and written by another thread, as waiting for the disk
// would. The rest runs on the emulation thread.
public abstract partial class LocalEmulatorHost
{
    private PendingSave? _autosave;
    private Task? _autosaveWrite;

    /// <summary>Drop an automatic save under way and start counting towards the next one.</summary>
    private void RestartAutosave()
    {
        _autosave = null;
        _framesSinceSave = 0;
    }

    /// <summary>
    /// Wait for an automatic save being written, before anything newer is, so that it cannot
    /// replace that. It no longer matters whether it succeeded.
    /// </summary>
    private void SettleAutosave()
    {
        if (_autosaveWrite is { } write)
        {
            _autosaveWrite = null;
            ((IAsyncResult)write).AsyncWaitHandle.WaitOne();
        }
    }

    /// <summary>After each frame: take an automatic save when one is due, or continue with the one under way.</summary>
    private void RunAutosave(LocalSession session)
    {
        _framesSinceSave++;
        try
        {
            if (_autosaveWrite is { } write)
            {
                if (write.IsCompleted)
                {
                    _autosaveWrite = null;
                    write.GetAwaiter().GetResult();
                    ReportSaved(session);
                }
            }
            else if (_autosave is { } save)
            {
                if (save.Session.Advance())
                {
                    _autosave = null;
                    byte[] container = save.Session.Finish();
                    CardLibrary cards = Cards;
                    _autosaveWrite = Task.Run(async () =>
                    {
                        // The card is stored first, so a failure leaves the previous save in place.
                        if (save.Card is not null)
                        {
                            await cards.StoreAsync(save.Card);
                        }
                        session.Store(container);
                    });
                }
            }
            else if (_framesSinceSave >= FramesPerSave)
            {
                _framesSinceSave = 0;
                // Card and session at the same machine boundary.
                _autosave = new PendingSave(Cards.Capture(session.Machine), session.BeginCapture());
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _events?.OnStatus($"Saving failed: {exception.Message}");
        }
    }

    private void ReportSaved(LocalSession session)
    {
        _events?.OnStatus($"Saved at {DateTime.Now:T} ({session.LastSaveMilliseconds:F0} ms).");
    }
}
