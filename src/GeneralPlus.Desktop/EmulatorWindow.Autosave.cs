// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Desktop;

// Saves taken while the game runs, encoded a slice per frame so that they do not hold up a frame.
internal sealed partial class EmulatorWindow
{
    private const ulong FramesPerSave = 900;
    private PendingSave? _autosave;
    private ulong _nextSave;

    /// <summary>Drop an automatic save under way; the next is due a full interval after the given frame.</summary>
    private void ScheduleAutosave(ulong frame)
    {
        _autosave = null;
        _nextSave = frame + FramesPerSave;
    }

    /// <summary>After each frame: take an automatic save when one is due, or continue with the one under way.</summary>
    private void RunAutosave()
    {
        lock (_emulation.Gate)
        {
            if (_autosave is { } save)
            {
                if (save.Session.Advance())
                {
                    _autosave = null;
                    CreateSaveDirectory();
                    // The card is stored first, so a failure leaves the previous save in place.
                    if (save.Card is not null)
                    {
                        _cards.StoreAsync(save.Card).GetAwaiter().GetResult();
                    }
                    _session?.StoreSave(save.Session.Finish());
                }
            }
            else if (Machine.Frames >= _nextSave)
            {
                if (_session is null || _replayReadOnly || _options.SavePath is null)
                {
                    // Nothing to encode; an inserted card may still be stored.
                    SaveSessionCore();
                    return;
                }
                ScheduleAutosave(Machine.Frames);
                // Card and session at the same machine boundary.
                _autosave = new PendingSave(_cards.Capture(Machine), _session.CaptureSave(HostSeconds()));
            }
        }
    }

    private void CreateSaveDirectory()
    {
        if (_options.SavePath is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_options.SavePath))!);
        }
    }
}
