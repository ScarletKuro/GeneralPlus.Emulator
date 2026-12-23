// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;

namespace GeneralPlus.Hosting;

// Saving, importing and exporting the open game.
public abstract partial class LocalEmulatorHost
{
    /// <inheritdoc/>
    public Task<string> ImportSaveAsync(byte[] container)
    {
        return RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("Open the game the save belongs to first.");
            // The session is not saved first, as the import replaces it; the
            // card is, since it belongs to the library rather than the session.
            if (!SaveCard())
            {
                throw new EmulatorHostException("The inserted card could not be saved, so the save was not imported.");
            }
            Attach(OpenSession(session.RomName, session.Rom, container, session.BootRom));
            return WithCard($"Imported the save. {_session.StartStatus()}", ReconnectCard());
        });
    }

    /// <inheritdoc/>
    public async Task ExportSaveAsync()
    {
        (byte[] container, string name) = await RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("No game is open.");
            // The card first, as for every save: the export must not resume against older card data.
            if (!SaveCard())
            {
                throw new EmulatorHostException("The inserted card could not be saved, so the save was not exported.");
            }
            try
            {
                byte[] saved = session.Save();
                RestartAutosave();
                return (saved, session.Controls.Name);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                throw new EmulatorHostException(exception.Message, exception);
            }
        });
        string fileName = string.Concat(name.Select(
            character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)) + ".sav";
        await ExportAsync(fileName, container);
    }

    /// <inheritdoc/>
    public void Save()
    {
        Post(() => SaveSession());
    }

    // False when there is a game that could not be saved; the status then says why.
    private bool SaveSession()
    {
        if (_session is null)
        {
            return true;
        }
        if (!SaveCard())
        {
            return false;
        }
        try
        {
            _session.Save();
            RestartAutosave();
            ReportSaved(_session);
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _events?.OnStatus($"Saving failed: {exception.Message}");
            return false;
        }
    }
}
