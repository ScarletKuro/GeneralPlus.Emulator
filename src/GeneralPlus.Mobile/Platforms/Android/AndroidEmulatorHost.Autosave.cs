// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Mobile.Emulation;

namespace GeneralPlus.Mobile;

// Saves taken while the game runs, encoded a slice per frame so that they do
// not hold up a frame. Everything here runs on the emulation thread.
internal sealed partial class AndroidEmulatorHost
{
    private PendingSave? _autosave;

    /// <summary>Drop an automatic save under way and start counting towards the next one.</summary>
    private void RestartAutosave()
    {
        _autosave = null;
        _framesSinceSave = 0;
    }

    /// <summary>After each frame: take an automatic save when one is due, or continue with the one under way.</summary>
    private void RunAutosave(AndroidSession session)
    {
        _framesSinceSave++;
        try
        {
            if (_autosave is { } save)
            {
                if (save.Session.Advance())
                {
                    _autosave = null;
                    // The card is stored first, so a failure leaves the previous save in place.
                    if (save.Card is not null)
                    {
                        Cards.StoreAsync(save.Card).GetAwaiter().GetResult();
                    }
                    session.Store(save.Session.Finish());
                    ReportSaved(session);
                }
            }
            else if (_framesSinceSave >= FramesPerSave)
            {
                _framesSinceSave = 0;
                // Card and session at the same machine boundary.
                _autosave = new PendingSave(Cards.Capture(session.Machine), session.BeginSave());
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _events?.OnStatus($"Saving failed: {exception.Message}");
        }
    }

    private void ReportSaved(AndroidSession session)
    {
        _events?.OnStatus($"Saved at {DateTime.Now:T} ({session.LastSaveMilliseconds:F0} ms).");
    }
}
