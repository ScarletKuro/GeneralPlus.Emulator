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
            return Import(session, container, "Imported the save");
        });
    }

    /// <inheritdoc/>
    public Task<bool> HasPreviousSaveAsync()
    {
        return RunAsync(() => _session is { HasPreviousSave: true });
    }

    /// <inheritdoc/>
    public Task<string> RestorePreviousSaveAsync()
    {
        return RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("No game is open.");
            byte[]? previous;
            try
            {
                previous = session.LoadPreviousSave();
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                throw new EmulatorHostException(exception.Message, exception);
            }
            return Import(session, previous ?? throw new EmulatorHostException("There is no previous save."),
                "Restored the previous save");
        });
    }

    // Continues the game from a save. The running session is kept as the previous save.
    private string Import(LocalSession session, byte[] container, string done)
    {
        // The card belongs to the library rather than the session, so it is saved for itself.
        if (!SaveCard())
        {
            throw new EmulatorHostException("The inserted card could not be saved, so the save was not loaded.");
        }
        // An automatic save under way is older than the one the import makes of the running session.
        RestartAutosave();
        Attach(OpenSession(session.RomName, session.Rom, session.BootRom, session.Controls.Id, container, session));
        return WithCard(ImportStatus.Describe(done, _session.Resumed, _session.StartStatus()), ReconnectCard());
    }

    /// <inheritdoc/>
    public async Task ExportSaveAsync()
    {
        (byte[] container, string name, string? failure) = await RunAsync(() =>
        {
            LocalSession session = _session ?? throw new EmulatorHostException("No game is open.");
            byte[] captured;
            try
            {
                captured = session.Capture();
            }
            catch (InvalidDataException exception)
            {
                throw new EmulatorHostException(exception.Message, exception);
            }
            return (captured, session.Controls.Name, StoreForExport(session, captured));
        });
        string fileName = string.Concat(name.Select(
            character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)) + ".sav";
        await ExportAsync("Export save", fileName, container);
        if (failure is not null)
        {
            _events?.OnStatus(failure);
        }
    }

    // Stores what is about to be exported. A failure, which this returns for the player, does not stop
    // the export: the file is then the only way to keep the progress.
    private string? StoreForExport(LocalSession session, byte[] container)
    {
        // The card first, as for every save: a stored session must not resume against older card data.
        if (StoreCard() is { } cardFailure)
        {
            return ExportStatus.Describe(cardFailure, cardLost: true);
        }
        try
        {
            session.Store(container);
            RestartAutosave();
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return ExportStatus.Describe(exception.Message, cardLost: false);
        }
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
