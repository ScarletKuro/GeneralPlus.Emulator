// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;
using GeneralPlus.Hosting;
using Microsoft.AspNetCore.Components.Forms;

namespace GeneralPlus.Interface;

public partial class EmulatorApp
{
    private const int ReadSize = 1024 * 1024;
    private const string TooLarge = "The file is too large to be a ROM.";

    // Long enough for the browser to draw the loading screen: it cannot while the page works.
    private static readonly TimeSpan DrawTime = TimeSpan.FromMilliseconds(40);

    // The file being opened, shown over the screen: a large one takes seconds on a phone.
    private string? _opening;
    private int _openingPercent;

    // The ROM that did not open last, to try again with a profile the player imports for it.
    private (string Name, RomImage Rom)? _unopened;

    // A message that something did not open. The fullscreen layout shows the status line only for errors.
    private string? _failure;

    private bool Failed => _failure is not null && _message == _failure;

    private void ReportFailure(string problem) => _message = _failure = problem;

    private Task OpenFileAsync(IBrowserFile file)
    {
        // Reading it checks the size, with the message for a file that is not a ROM.
        return OpenFileAsync(new HostFile(file.Name, file.Size, file.OpenReadStream(long.MaxValue)));
    }

    private Task OpenFileAsync(HostFile file) => OpenRomAsync(file.Name, () => ReadRomAsync(file));

    private async Task PickRomAsync()
    {
        try
        {
            if (await Host.PickFileAsync() is { } file)
            {
                await OpenFileAsync(file);
            }
        }
        catch (EmulatorHostException exception)
        {
            ReportFailure($"The file could not be opened: {exception.Message}");
        }
    }

    private async Task<byte[]> ReadRomAsync(HostFile file)
    {
        await using Stream contents = file.Contents;
        if (file.Size > CartridgeFile.MaximumSize)
        {
            throw new IOException(TooLarge);
        }
        // Holds the whole file from the start where its size is known, so that it is not copied again.
        var rom = new MemoryStream((int)(file.Size ?? 0));
        var piece = new byte[ReadSize];
        while (await contents.ReadAsync(piece) is var read and > 0)
        {
            if (rom.Length + read > CartridgeFile.MaximumSize)
            {
                throw new IOException(TooLarge);
            }
            rom.Write(piece, 0, read);
            int percent = file.Size is { } size and > 0 ? (int)Math.Min(100 * rom.Length / size, 100) : 0;
            if (percent != _openingPercent)
            {
                _openingPercent = percent;
                StateHasChanged();
            }
        }
        return rom.Length == rom.Capacity ? rom.GetBuffer() : rom.ToArray();
    }

    /// <summary>Opens the game <paramref name="read"/> gives, behind the loading screen; false when it did not open.</summary>
    private Task<bool> OpenRomAsync(string name, Func<Task<byte[]>> read)
    {
        return OpenRomAsync(name, async () =>
        {
            byte[] contents = await read();
            _openingPercent = 100;
            StateHasChanged();
            await Task.Delay(DrawTime);
            return await Client.PrepareRomAsync(contents);
        }, null);
    }

    // With the profile the player has just imported for the ROM, if there is one.
    private async Task<bool> OpenRomAsync(string name, Func<Task<RomImage>> prepare, HandheldControls? imported)
    {
        if (_catalog is null)
        {
            return false;
        }
        RomImage? rom = null;
        try
        {
            _unopened = null;
            _message = $"Opening {name}…";
            _opening = name;
            _openingPercent = 0;
            StateHasChanged();
            rom = await prepare();
            string settingKey = "profile:" + rom.Fingerprint.Sha256;
            RememberedProfile remembered = imported is not null ? RememberedProfile.Choose(imported.Id, _catalog, rom)
                : RememberedProfile.Recall(await LoadSettingAsync(settingKey), _catalog, rom);
            if (remembered.Selection is null)
            {
                _opening = null;
                if (await AskForDeviceAsync(name, rom) is not { } device)
                {
                    _message = Client.Controls is null ? Ready : null;
                    return false;
                }
                _opening = name;
                StateHasChanged();
                // The profiles may have changed meanwhile.
                remembered = RememberedProfile.Choose(device, _catalog, rom);
            }
            string selection = remembered.Selection ?? "auto";
            bool discard = false;
            while (!await Client.OpenAsync(name, rom, _catalog, selection, discard))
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
            if (remembered.Replacement is { } replacement)
            {
                await StoreSettingAsync(settingKey, replacement);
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
            ReportFailure($"{name} could not be opened: {exception.Message}");
            if (rom is not null && CartridgeFile.IsSupportedSize(rom.Contents.Length))
            {
                _unopened = (name, rom);
            }
            return false;
        }
        finally
        {
            _opening = null;
        }
    }
}
