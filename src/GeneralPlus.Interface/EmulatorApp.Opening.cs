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

    private Task OpenAsync(IBrowserFile file)
    {
        return ReadAndOpenAsync(file.Name, file.Size, () => file.OpenReadStream(CartridgeFile.MaximumSize));
    }

    private async Task PickRomAsync()
    {
        try
        {
            if (await Host.PickFileAsync() is { } file)
            {
                await ReadAndOpenAsync(file.Name, file.Size, () => file.Contents);
            }
        }
        catch (EmulatorHostException exception)
        {
            _message = $"The file could not be opened: {exception.Message}";
        }
    }

    private async Task ReadAndOpenAsync(string name, long? size, Func<Stream> open)
    {
        try
        {
            _opening = name;
            _openingPercent = 0;
            StateHasChanged();
            byte[] rom;
            await using (Stream input = open())
            {
                if (size > CartridgeFile.MaximumSize)
                {
                    throw new IOException("The file is too large to be a ROM.");
                }
                rom = size is { } length ? await ReadRomAsync(input, (int)length) : await ReadRomAsync(input);
            }
            await OpenRomAsync(name, rom);
        }
        catch (IOException exception)
        {
            _message = $"{name} could not be opened: {exception.Message}";
        }
        finally
        {
            _opening = null;
        }
    }

    /// <summary>Reads a file whose provider does not say how long it is.</summary>
    private static async Task<byte[]> ReadRomAsync(Stream input)
    {
        using var rom = new MemoryStream();
        var piece = new byte[ReadSize];
        while (await input.ReadAsync(piece) is var read and > 0)
        {
            if (rom.Length + read > CartridgeFile.MaximumSize)
            {
                throw new IOException("The file is too large to be a ROM.");
            }
            rom.Write(piece, 0, read);
        }
        return rom.ToArray();
    }

    private async Task<byte[]> ReadRomAsync(Stream input, int length)
    {
        byte[] rom = new byte[length];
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
            RomFingerprint fingerprint = await Client.FingerprintAsync(rom);
            string settingKey = "profile:" + fingerprint.Sha256;
            RememberedProfile remembered = RememberedProfile.Recall(await LoadSettingAsync(settingKey), catalog, rom, fingerprint);
            bool discard = false;
            while (!await Client.OpenAsync(name, rom, catalog, remembered.Selection, discard, fingerprint))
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
