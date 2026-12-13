// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Devices;

/// <summary>Persistent local card images; imported sources remain unchanged.</summary>
public sealed class CardLibrary(Func<string, Task<byte[]?>> load, Func<string, byte[], Task> store)
{
    private const string IndexKey = "cards:index";
    private CardInfo[]? _cards;
    private readonly SemaphoreSlim _gate = new(1);

    /// <summary>Snapshot an inserted card's writable contents into its library entry.</summary>
    public async Task SaveAsync(Gpl951xx machine)
    {
        if (machine.RemovableFlash is not { } flash)
        {
            return;
        }
        string hash = machine.RemovableFlashHash;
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

    /// <summary>Execute a card operation at a host-controlled machine boundary.</summary>
    public async Task<CardSlotState> ExecuteAsync(Gpl951xx machine, CardCommand command)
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
                    CardImage.Validate(image);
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
                    break;
                case CardOperation.Insert:
                    CardInfo card = _cards!.FirstOrDefault(card => card.Hash == command.Hash)
                        ?? throw new InvalidDataException("This card is not in the local library.");
                    byte[] contents = await load("card:" + card.Hash)
                        ?? throw new InvalidDataException("The stored card image is missing. Import it again.");
                    machine.InsertRemovableFlash(contents, card.Hash, card.Name);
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

    private async Task StoreCardAsync(string hash, string name, byte[] image)
    {
        var card = new CardInfo(hash, name, image.Length, BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(50)),
            BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(48)));
        await store("card:" + hash, image);
        CardInfo[] updated = _cards!.Where(existing => existing.Hash != hash).Append(card)
            .OrderBy(existing => existing.Name, StringComparer.OrdinalIgnoreCase).ToArray();
        if (!_cards.SequenceEqual(updated))
        {
            await store(IndexKey, JsonSerializer.SerializeToUtf8Bytes(updated, CardJsonContext.Default.CardInfoArray));
            _cards = updated;
        }
    }
}
