// SPDX-License-Identifier: GPL-2.0-or-later
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices;

namespace GeneralPlus.Player;

// Choosing files, dropping them on the window, and reading and writing them.
internal sealed partial class MainWindow
{
    private static readonly FilePickerFileType RomFiles = new("ROM images") { Patterns = ["*.bin", "*.rom"] };
    private static readonly FilePickerFileType SaveFiles = new("GeneralPlus saves") { Patterns = ["*.sav"] };
    private static readonly FilePickerFileType BootRomFiles = new("BIOS images") { Patterns = ["*.bin", "*.rom"] };
    private static readonly FilePickerFileType CardFiles = new("Card images") { Patterns = ["*.bin"] };

    private async void OnOpenRom(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => await OpenRomAsync();

    private async Task OpenRomAsync()
    {
        if (await PickAsync("Open ROM", RomFiles) is { } file)
        {
            using (file)
            {
                await OpenAsync(file);
            }
        }
    }

    private async Task OpenRomFileAsync(string path)
    {
        if (await StorageProvider.TryGetFileFromPathAsync(Path.GetFullPath(path)) is not { } file)
        {
            Player.Report($"{path} was not found.");
            return;
        }
        using (file)
        {
            await OpenAsync(file);
        }
    }

    private async Task OpenAsync(IStorageFile file)
    {
        if (await ReadAsync(file, CartridgeFile.MaximumSize) is { } rom)
        {
            await Player.OpenRomAsync(file.Name, rom);
        }
    }

    private async void OnInsertCard(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        Button menu = More.IsVisible ? More : Card;
        menu.Flyout?.Hide();
        if (await PickAsync("Insert card", CardFiles) is not { } file)
        {
            return;
        }
        using (file)
        {
            if (await ReadAsync(file, CardImage.MaximumSize) is { } image)
            {
                await Player.InsertCardAsync(file.Name, image);
                // Shows the inserted card, or why it was refused.
                ShowCards();
            }
        }
    }

    private async Task ChooseBootRomAsync()
    {
        using IStorageFile? file = await PickAsync("Choose BIOS", BootRomFiles);
        // Remembered by its path, to be read again at the next start.
        if (file?.TryGetLocalPath() is { } path)
        {
            await Player.ChooseBootRomAsync(path);
        }
    }

    private async Task ImportSaveAsync()
    {
        if (await PickAsync("Import save", SaveFiles) is { } file)
        {
            using (file)
            {
                await ImportAsync(file);
            }
        }
    }

    private async Task ImportAsync(IStorageFile file)
    {
        if (await ReadAsync(file, PlayerViewModel.MaximumSaveSize) is { } save)
        {
            await Player.ImportSaveAsync(file.Name, save);
        }
    }

    private async Task ExportAsync(string fileName, byte[] container)
    {
        using IStorageFile? file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Export save",
            SuggestedFileName = fileName,
            DefaultExtension = "sav",
            FileTypeChoices = [SaveFiles],
        });
        if (file is null)
        {
            return;
        }
        await using (Stream output = await file.OpenWriteAsync())
        {
            await output.WriteAsync(container);
        }
        Player.Report($"Exported the save to {file.Name}.");
    }

    // A dropped save goes into the open game; anything else is opened as a game.
    private async void OnDrop(object? sender, DragEventArgs e)
    {
        if (Player is not { Ready: true, DialogOpen: false } || e.DataTransfer.TryGetFile() is not IStorageFile file)
        {
            return;
        }
        e.Handled = true;
        using (file)
        {
            if (Player.Playing && file.Name.EndsWith(".sav", StringComparison.OrdinalIgnoreCase))
            {
                await ImportAsync(file);
            }
            else
            {
                await OpenAsync(file);
            }
        }
    }

    private async Task<IStorageFile?> PickAsync(string title, FilePickerFileType type)
    {
        IReadOnlyList<IStorageFile> files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = [type, FilePickerFileTypes.All],
        });
        return files.Count == 0 ? null : files[0];
    }

    private async Task<byte[]?> ReadAsync(IStorageFile file, long maximum)
    {
        try
        {
            await using Stream input = await file.OpenReadAsync();
            if (input.Length > maximum)
            {
                Player.Report($"{file.Name} is too large.");
                return null;
            }
            byte[] contents = new byte[input.Length];
            await input.ReadExactlyAsync(contents);
            return contents;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Player.Report($"{file.Name} could not be read: {exception.Message}");
            return null;
        }
    }
}
