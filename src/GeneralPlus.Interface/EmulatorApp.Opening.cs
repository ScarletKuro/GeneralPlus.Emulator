// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using Microsoft.AspNetCore.Components.Forms;

namespace GeneralPlus.Interface;

public partial class EmulatorApp
{
    private const int ReadSize = 1024 * 1024;

    // Long enough for the browser to draw the loading screen: it cannot while the page works.
    private static readonly TimeSpan DrawTime = TimeSpan.FromMilliseconds(40);

    // The file being opened, shown over the screen: a large one takes seconds on a phone.
    private string? _opening;
    private int _openingPercent;

    private async Task OpenAsync(InputFileChangeEventArgs change)
    {
        try
        {
            _opening = change.File.Name;
            byte[] rom = await ReadRomAsync(change.File);
            await OpenRomAsync(change.File.Name, rom);
        }
        catch (IOException exception)
        {
            _message = $"{change.File.Name} could not be opened: {exception.Message}";
        }
        finally
        {
            _opening = null;
        }
    }

    private async Task<byte[]> ReadRomAsync(IBrowserFile file)
    {
        _openingPercent = 0;
        await using Stream input = file.OpenReadStream(CartridgeFile.MaximumSize);
        byte[] rom = new byte[checked((int)file.Size)];
        for (int read = 0; read < rom.Length;)
        {
            int size = Math.Min(ReadSize, rom.Length - read);
            await input.ReadExactlyAsync(rom.AsMemory(read, size));
            read += size;
            int percent = (int)(100L * read / rom.Length);
            if (percent != _openingPercent)
            {
                _openingPercent = percent;
                StateHasChanged();
            }
        }
        return rom;
    }

    private async Task<bool> OpenRomAsync(string name, byte[] rom)
    {
        if (_catalog is not { } catalog)
        {
            return false;
        }
        try
        {
            _message = $"Opening {name}…";
            _opening = name;
            _openingPercent = 100;
            StateHasChanged();
            await Task.Delay(DrawTime);
            // Reading through the whole ROM would hold up the Android app's interface.
            string settingKey = await Task.Run(() => ProfileSettingKey(rom));
            string? stored = await LoadSettingAsync(settingKey);
            RememberedProfile remembered = await Task.Run(() => RememberedProfile.Recall(stored, catalog, rom));
            bool discard = false;
            while (!await Client.OpenAsync(name, rom, catalog, remembered.Selection, discard))
            {
                UnsavedAnswer answer = await AskUnsavedAsync();
                if (answer == UnsavedAnswer.KeepPlaying)
                {
                    _message = null;
                    return false;
                }
                discard = answer == UnsavedAnswer.Discard;
            }
            _profileSettingKey = settingKey;
            if (remembered.Outdated)
            {
                await StoreSettingAsync(settingKey, remembered.Selection);
            }
            if (Client.Controls is { } controls && _interface is not null)
            {
                await _interface.SetGameKeysAsync(KeyboardMap.GameKeys(controls));
            }
            _message = remembered.Notice;
            return true;
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException
            or ArgumentException or EmulatorHostException)
        {
            _message = $"{name} could not be opened: {exception.Message}";
            return false;
        }
        finally
        {
            _opening = null;
        }
    }
}
