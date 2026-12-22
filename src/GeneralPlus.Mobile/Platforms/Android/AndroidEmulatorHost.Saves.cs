// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Devices;
using GeneralPlus.Interface;
using GeneralPlus.Mobile.Emulation;
using Path = System.IO.Path;

namespace GeneralPlus.Mobile;

// Saving, importing and exporting the open game.
internal sealed partial class AndroidEmulatorHost
{
    public Task<string> ImportSaveAsync(byte[] container)
    {
        return RunAsync(() =>
        {
            byte[] rom = _session?.Rom ?? throw new EmulatorHostException("Open the game the save belongs to first.");
            // The session is not saved first, as the import replaces it; the
            // card is, since it belongs to the library rather than the session.
            if (!SaveCard())
            {
                throw new EmulatorHostException("The inserted card could not be saved, so the save was not imported.");
            }
            Attach(OpenSession(rom, container));
            return WithCard($"Imported the save. {_session.StartStatus()}", ReconnectCard());
        });
    }

    public async Task ExportSaveAsync()
    {
        (byte[] container, string name) = await RunAsync(() =>
        {
            AndroidSession session = _session ?? throw new EmulatorHostException("No game is open.");
            // The card first, as for every save: the export must not resume against older card data.
            if (!SaveCard())
            {
                throw new EmulatorHostException("The inserted card could not be saved, so the save was not exported.");
            }
            return (session.Save(), session.Controls.Name);
        });
        string fileName = string.Concat(name.Select(
            character => Path.GetInvalidFileNameChars().Contains(character) ? '_' : character)) + ".sav";
        string path = Path.Combine(FileSystem.CacheDirectory, fileName);
        await File.WriteAllBytesAsync(path, container);
        await Share.Default.RequestAsync(new ShareFileRequest("Export save", new ShareFile(path)));
    }

    public void Save()
    {
        Post(SaveSession);
    }

    private void SaveSession()
    {
        if (_session is null)
        {
            return;
        }
        if (!SaveCard())
        {
            return;
        }
        try
        {
            _session.Save();
            _framesSinceSave = 0;
            _events?.OnStatus($"Saved at {DateTime.Now:T} ({_session.LastSaveMilliseconds:F0} ms).");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _events?.OnStatus($"Saving failed: {exception.Message}");
        }
    }
}
