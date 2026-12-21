// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Devices.Profiles;

namespace GeneralPlus.Devices;

/// <summary>
/// Persistent local card images; imported sources remain unchanged. The
/// library is the only home of a card's contents: device checkpoints record
/// which card was inserted, and <see cref="ReconnectAsync"/> inserts it again.
/// </summary>
/// <remarks>
/// Each card is two entries, <c>card:HASH</c> (contents) and
/// <c>cardinfo:HASH</c> (its listing), so libraries sharing storage, such as
/// browser tabs, never rewrite each other's entries.
/// </remarks>
/// <param name="load">Reads an entry, or null when absent.</param>
/// <param name="store">Writes an entry.</param>
/// <param name="list">The keys of all entries starting with a prefix.</param>
public sealed class CardLibrary(
    Func<string, Task<byte[]?>> load,
    Func<string, byte[], Task> store,
    Func<string, Task<IReadOnlyList<string>>> list)
{
    private const string ContentsPrefix = "card:";
    private const string InfoPrefix = "cardinfo:";
    private readonly SemaphoreSlim _gate = new(1);
    // The contents last stored or loaded for a card: an unchanged card is not written again.
    private string _storedHash = "";
    private byte[] _storedImage = [];
    // Snapshots are numbered as taken; the library holds the contents of the newest stored or loaded.
    private long _snapshots;
    private long _storedSnapshot;

    /// <summary>
    /// Take the inserted card's contents now when they changed since last
    /// stored; null otherwise. Capture at the same machine boundary as the
    /// session's checkpoint, then <see cref="StoreAsync"/> it, so the two agree.
    /// </summary>
    public CardSnapshot? Capture(IMachine board)
    {
        return board is Gpl951xx machine && machine.RemovableFlash is { } flash && Unsaved(machine)
            ? new CardSnapshot(machine.RemovableFlashHash, machine.RemovableFlashName, flash.Data.ToArray(),
                Interlocked.Increment(ref _snapshots))
            : null;
    }

    /// <summary>Store a captured card in its library entry, unless a newer snapshot was stored meanwhile.</summary>
    public async Task StoreAsync(CardSnapshot snapshot)
    {
        await _gate.WaitAsync();
        try
        {
            await StoreSnapshotAsync(snapshot);
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>Store an inserted card's writable contents in its library entry, when they changed.</summary>
    public async Task SaveAsync(IMachine machine)
    {
        await _gate.WaitAsync();
        try
        {
            // Taken inside the gate, after any slot operation before it.
            if (Capture(machine) is { } snapshot)
            {
                await StoreSnapshotAsync(snapshot);
            }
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
    public async Task<string?> ReconnectAsync(IMachine board)
    {
        if (board is not Gpl951xx machine)
        {
            return null;
        }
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
                contents = await load(ContentsPrefix + hash);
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
    /// <param name="board">The machine whose slot to change.</param>
    /// <param name="slot">The device's card slot, whose signatures imported images must carry.</param>
    /// <param name="command">The operation.</param>
    public async Task<CardSlotState> ExecuteAsync(IMachine board, CardSlotProfile slot, CardCommand command)
    {
        if (board is not Gpl951xx machine)
        {
            throw new NotSupportedException("This machine has no removable flash slot.");
        }
        await _gate.WaitAsync();
        try
        {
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
                    byte[] current = await load(ContentsPrefix + hash) ?? image;
                    await StoreCardAsync(hash, name, current);
                    incoming = (current, hash, name);
                    break;
                case CardOperation.Insert:
                    CardInfo card = (await ListAsync()).FirstOrDefault(card => card.Hash == command.Hash)
                        ?? throw new InvalidDataException("This card is not in the local library.");
                    byte[] contents = await load(ContentsPrefix + card.Hash)
                        ?? throw new InvalidDataException("The stored card image is missing. Import it again.");
                    incoming = (contents, card.Hash, card.Name);
                    break;
                case CardOperation.Eject:
                case CardOperation.List:
                    break;
                default:
                    throw new InvalidDataException("Unknown card operation.");
            }
            CardInfo[] cards = await ListAsync();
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
            return new CardSlotState(cards, machine.RemovableFlash is null ? null : machine.RemovableFlashHash,
                machine.RemovableFlash is null ? null : machine.RemovableFlashName);
        }
        finally
        {
            _gate.Release();
        }
    }

    // Every card's listing, sorted by name.
    private async Task<CardInfo[]> ListAsync()
    {
        IReadOnlyList<string> keys = await list(InfoPrefix);
        var cards = new List<CardInfo>(keys.Count);
        foreach (string key in keys)
        {
            if (await load(key) is not { } entry)
            {
                continue;
            }
            try
            {
                if (JsonSerializer.Deserialize(entry, CardJsonContext.Default.CardInfo) is { } card)
                {
                    cards.Add(card);
                }
            }
            catch (JsonException exception)
            {
                throw new InvalidDataException("A card library entry could not be read.", exception);
            }
        }
        return cards.OrderBy(card => card.Name, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private bool Unsaved(Gpl951xx machine)
    {
        return machine.RemovableFlash is { } flash
            && !(machine.RemovableFlashHash == _storedHash && flash.Data.Span.SequenceEqual(_storedImage));
    }

    // Firmware may write during a store; store again until a snapshot is current.
    // The caller holds the gate, so the card checked here is the one stored.
    private async Task StoreUntilSavedAsync(Gpl951xx machine)
    {
        for (int attempt = 0; Capture(machine) is { } snapshot; attempt++)
        {
            if (attempt == 8)
            {
                throw new IOException("The card is busy being written; try again.");
            }
            await StoreSnapshotAsync(snapshot);
        }
    }

    private async Task StoreSnapshotAsync(CardSnapshot snapshot)
    {
        if (snapshot.Sequence <= _storedSnapshot)
        {
            return;
        }
        await StoreCardAsync(snapshot.Hash, snapshot.Name, snapshot.Image);
        _storedSnapshot = snapshot.Sequence;
    }

    private void Remember(string hash, byte[] image)
    {
        _storedHash = hash;
        _storedImage = image;
        _storedSnapshot = Interlocked.Increment(ref _snapshots);
    }

    private async Task StoreCardAsync(string hash, string name, byte[] image)
    {
        var card = new CardInfo(hash, name, image.Length, BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(50)),
            BinaryPrimitives.ReadUInt16LittleEndian(image.AsSpan(48)));
        await store(ContentsPrefix + hash, image);
        await store(InfoPrefix + hash, JsonSerializer.SerializeToUtf8Bytes(card, CardJsonContext.Default.CardInfo));
        _storedHash = hash;
        _storedImage = image;
    }
}
