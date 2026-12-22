// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Player;

// Starting games from a reference BIOS the player supplies.
internal sealed partial class PlayerViewModel
{
    /// <summary>The size of a BIOS image.</summary>
    public const int BootRomSize = 8192;

    /// <summary>Whether games start from a BIOS.</summary>
    public bool HasBootRom => _host.HasBootRom;

    /// <summary>Which BIOS games start from.</summary>
    public string BootRomName => HasBootRom && _settings.BootRom is { } path ? Path.GetFileName(path) : "None. Games start without one.";

    /// <summary>Starts games from the BIOS in a file, beginning with the open one.</summary>
    public async Task ChooseBootRomAsync(string path)
    {
        if (ReadBootRom(path) is { } image)
        {
            await ApplyBootRomAsync(image, path);
        }
    }

    /// <summary>Starts games without a BIOS again.</summary>
    public Task RemoveBootRomAsync() => ApplyBootRomAsync(null, null);

    private async Task ApplyBootRomAsync(byte[]? image, string? path)
    {
        _host.BootRom = image;
        Remember(_settings with { BootRom = path });
        // Opening the game again saves it first; each way of starting has its own save.
        if (_openRom is { } open && Playing)
        {
            await OpenRomAsync(open.Name, open.Contents);
        }
    }

    private void LoadBootRom()
    {
        if (_settings.BootRom is { } path)
        {
            _host.BootRom = ReadBootRom(path);
        }
    }

    private byte[]? ReadBootRom(string path)
    {
        try
        {
            if (new FileInfo(path).Length == BootRomSize)
            {
                return File.ReadAllBytes(path);
            }
            Report($"{Path.GetFileName(path)} is not a BIOS image: it must have {BootRomSize} bytes.");
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Report($"The BIOS could not be read, so games start without it: {exception.Message}");
        }
        return null;
    }
}
