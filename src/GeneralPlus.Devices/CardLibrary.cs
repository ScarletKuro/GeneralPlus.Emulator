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
        if (machine.RemovableFlash is not { } flash)
        {
            return;
        }
        string hash = machine.RemovableFlashHash;
        if (hash == _storedHash && flash.Data.Span.SequenceEqual(_storedImage))
        {
            return;
        }
        string name = machine.RemovableFlashName;
        byte[] image = flash.Data.ToArray();
        await _gate.WaitAsync();
        try
        {
            await LoadIndexAsync();
            await StoreCardAsync(hash, name, image);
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

    /// <summary>Execute a card operation at a host-controlled machine boundary.</summary>
    /// <param name="machine">The machine whose slot to change.</param>
    /// <param name="slot">The device's card slot, whose signatures imported images must carry.</param>
    /// <param name="command">The operation.</param>
    public async Task<CardSlotState> ExecuteAsync(Gpl951xx machine, CardSlotProfile slot, CardCommand command)
    {
        await SaveAsync(machine);
        await _gate.WaitAsync();
        try
        {
            await LoadIndexAsync();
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
                    machine.InsertRemovableFlash(current, hash, name);
                    Remember(hash, current);
                    break;
                case CardOperation.Insert:
                    CardInfo card = _cards!.FirstOrDefault(card => card.Hash == command.Hash)
                        ?? throw new InvalidDataException("This card is not in the local library.");
                    byte[] contents = await load("card:" + card.Hash)
                        ?? throw new InvalidDataException("The stored card image is missing. Import it again.");
                    machine.InsertRemovableFlash(contents, card.Hash, card.Name);
                    Remember(card.Hash, contents);
                    break;
                case CardOperation.Eject:
                    machine.EjectRemovableFlash();
                    break;
                case CardOperation.List:
                    break;
                default:
                    throw new InvalidDataException("Unknown card operation.");
            }
            return new CardSlotState(_cards!, machine.RemovableFlash is null ? null : machine.RemovableFlashHash,
                machine.RemovableFlash is null ? null : machine.RemovableFlashName);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task LoadIndexAsync()
    {
        if (_cards is null)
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
