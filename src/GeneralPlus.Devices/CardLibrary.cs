// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using GeneralPlus.Core.Hardware;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// Persistent local card images; imported sources remain unchanged. The
/// library is the only home of a card's contents: device checkpoints record
/// which card was inserted, and <see cref="ReconnectAsync"/> inserts it again.
/// </summary>
public sealed class CardLibrary(Func<string, Task<byte[]?>> load, Func<string, byte[], Task> store)
{
    private const string IndexKey = "cards:index";
    private CardInfo[]? _cards;
    private readonly SemaphoreSlim _gate = new(1);
    // The contents last stored or loaded for a card: an unchanged card is not written again.
    private string _storedHash = "";
    private byte[] _storedImage = [];

    /// <summary>Store an inserted card's writable contents in its library entry, when they changed.</summary>
    public async Task SaveAsync(Gpl951xx machine)
    {
        if (!Unsaved(machine))
        {
            return;
        }
        await _gate.WaitAsync();
        try
        {
            await LoadIndexAsync();
            await StoreInsertedAsync(machine);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// After a session restore, insert the card the session had inserted from
    /// the library, continuing its transfer; when the library no longer has
    /// it, eject it. Returns a message for the player, or null.
    /// </summary>
    public async Task<string?> ReconnectAsync(Gpl951xx machine)
    {
        string hash = machine.PendingRemovableFlashHash;
        if (hash.Length == 0)
        {
            return null;
        }
        string name = machine.PendingRemovableFlashName;
        await _gate.WaitAsync();
        try
        {
            byte[]? contents;
            try
            {
                contents = await load("card:" + hash);
                if (contents is not null)
                {
                    machine.InsertRemovableFlash(contents, hash, name);
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                machine.EjectRemovableFlash();
                return $"The card {name} could not be read from the card library, so it was removed: {exception.Message}";
            }
            if (contents is null)
            {
                machine.EjectRemovableFlash();
                return $"The card {name} is not in this device's card library, so it was removed. Insert it again to use it.";
            }
            Remember(hash, contents);
            return null;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Execute a card operation. The host may keep running the machine during
    /// it: everything the operation needs is loaded first, then the inserted
    /// card is stored until no firmware write is left unsaved, and the slot
    /// changes right after that, with no wait in between.
    /// </summary>
    /// <param name="machine">The machine whose slot to change.</param>
    /// <param name="slot">The device's card slot, whose signatures imported images must carry.</param>
    /// <param name="command">The operation.</param>
    public async Task<CardSlotState> ExecuteAsync(Gpl951xx machine, CardSlotProfile slot, CardCommand command)
    {
        await _gate.WaitAsync();
        try
        {
            await LoadIndexAsync();
            // The card to insert, with its identity; null to eject or leave the slot.
            (byte[] Contents, string Hash, string Name)? incoming = null;
            switch (command.Operation)
            {
                case CardOperation.Import:
                    byte[] image = command.Image ?? throw new InvalidDataException("Choose a card image.");
                    CardImage.Validate(image, slot);
                    string hash = Convert.ToHexString(SHA256.HashData(image));
                    string name = Path.GetFileName(command.Name.Replace('\\', '/'));
                    if (string.IsNullOrWhiteSpace(name) || System.Text.Encoding.UTF8.GetByteCount(name) > 1024)
                    {
                        throw new InvalidDataException("Invalid card filename.");
                    }
                    // Importing the same source again preserves its existing pairing state.
                    byte[] current = await load("card:" + hash) ?? image;
                    await StoreCardAsync(hash, name, current);
                    incoming = (current, hash, name);
                    break;
                case CardOperation.Insert:
                    CardInfo card = _cards!.FirstOrDefault(card => card.Hash == command.Hash)
                        ?? throw new InvalidDataException("This card is not in the local library.");
                    byte[] contents = await load("card:" + card.Hash)
                        ?? throw new InvalidDataException("The stored card image is missing. Import it again.");
                    incoming = (contents, card.Hash, card.Name);
                    break;
                case CardOperation.Eject:
                case CardOperation.List:
                    break;
                default:
                    throw new InvalidDataException("Unknown card operation.");
            }
            await StoreUntilSavedAsync(machine);
            // From here to the end of the switch nothing waits, so no write is lost.
            switch (command.Operation)
            {
                case CardOperation.Import or CardOperation.Insert when incoming is { } card:
                    // The inserted card itself, stored just now, is newer than any earlier load.
                    byte[] contents = card.Hash == machine.RemovableFlashHash && machine.RemovableFlash is { } same
                        ? same.Data.ToArray() : card.Contents;
                    machine.InsertRemovableFlash(contents, card.Hash, card.Name);
                    Remember(card.Hash, contents);
                    break;
                case CardOperation.Eject:
                    machine.EjectRemovableFlash();
                    break;
            }
            return new CardSlotState(_cards!, machine.RemovableFlash is null ? null : machine.RemovableFlashHash,
                machine.RemovableFlash is null ? null : machine.RemovableFlashName);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Read every time: other library instances (browser tabs) share the storage.
    private async Task LoadIndexAsync()
    {
        byte[]? index = await load(IndexKey);
        try
        {
            _cards = index is null ? [] : JsonSerializer.Deserialize(index, CardJsonContext.Default.CardInfoArray)
                ?? throw new InvalidDataException("Invalid card library index.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The local card library index could not be read.", exception);
        }
    }

    private bool Unsaved(Gpl951xx machine)
    {
        return machine.RemovableFlash is { } flash
            && !(machine.RemovableFlashHash == _storedHash && flash.Data.Span.SequenceEqual(_storedImage));
    }

    // Snapshot and store the inserted card; the caller holds the gate.
    private Task StoreInsertedAsync(Gpl951xx machine)
    {
        SpiFlash flash = machine.RemovableFlash ?? throw new InvalidOperationException("No card is inserted.");
        return StoreCardAsync(machine.RemovableFlashHash, machine.RemovableFlashName, flash.Data.ToArray());
    }

    // Firmware may write during a store; store again until a snapshot is current.
    private async Task StoreUntilSavedAsync(Gpl951xx machine)
    {
        for (int attempt = 0; Unsaved(machine); attempt++)
        {
            if (attempt == 8)
            {
                throw new IOException("The card is busy being written; try again.");
            }
            await StoreInsertedAsync(machine);
        }
    }

    private void Remember(string hash, byte[] image)
    {
        _storedHash = hash;
        _storedImage = image;
    }

    private async Task StoreCardAsync(string hash, string name, byte[] image)
    {
        var card = new CardInfo(hash, name, image.Length, BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(50)),
            BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(48)));
        await store("card:" + hash, image);
        Remember(hash, image);
        CardInfo[] updated = _cards!.Where(existing => existing.Hash != hash).Append(card)
            .OrderBy(existing => existing.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        if (!_cards.SequenceEqual(updated))
        {
            await store(IndexKey, JsonSerializer.SerializeToUtf8Bytes(updated, CardJsonContext.Default.CardInfoArray));
            _cards = updated;
        }
    }
}
