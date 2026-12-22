// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices.JavaScript;
using GeneralPlus.Devices;
using GeneralPlus.Web.Interop;

namespace GeneralPlus.Web.Emulation;

// Saves taken while the game runs, encoded a slice per frame so that they do
// not hold up a frame: the worker has only the one thread.
internal sealed partial class WorkerEmulator
{
    private PendingSave? _autosave;

    /// <summary>
    /// Wait for the save gate. Whoever holds it saves the session or changes
    /// it, so an automatic save under way is dropped.
    /// </summary>
    private async Task EnterSaveGateAsync()
    {
        await _saveGate.WaitAsync();
        _autosave = null;
    }

    private void BeginAutosave(BrowserSession session)
    {
        _framesSinceSave = 0;
        try
        {
            // Card and session at the same machine boundary.
            _autosave = new PendingSave(_cards.Capture(session.Machine), session.BeginCapture());
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException)
        {
            WorkerBridge.PostStatus($"Saving failed: {exception.Message}");
        }
    }

    private void AdvanceAutosave()
    {
        if (_autosave is { } save && _session is { } session && save.Session.Advance())
        {
            _ = StoreAutosaveAsync(session, save);
        }
    }

    private async Task StoreAutosaveAsync(BrowserSession session, PendingSave save)
    {
        await _saveGate.WaitAsync();
        try
        {
            if (_autosave != save)
            {
                return;
            }
            _autosave = null;
            // The card is stored first, so a failure leaves the previous save in place.
            if (save.Card is not null)
            {
                await _cards.StoreAsync(save.Card);
            }
            await session.StoreAsync(save.Session.Finish());
            ReportSaved(session);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or JSException)
        {
            WorkerBridge.PostStatus($"Saving failed: {exception.Message}");
        }
        finally
        {
            _saveGate.Release();
        }
    }

    private static void ReportSaved(BrowserSession session)
    {
        WorkerBridge.PostStatus($"Saved at {DateTime.Now:T} ({session.LastSaveMilliseconds:F0} ms).");
    }
}
