// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Core.Storage;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private int _spi0SelectPort = -1;
    private int _spi0SelectBit;
    private bool _spi0SelectActiveLow = true;
    private bool _spi0Selected;
    private bool _spi0Command;
    private readonly Queue<byte> _spi0Receive = new();

    // A card a restored checkpoint had inserted, waiting for its contents:
    // its identity, size and the command it was in.
    private int _pendingCardSize;
    private SpiFlash? _pendingCardBus;

    /// <summary>The removable serial flash, or null when the slot is empty.</summary>
    public SpiFlash? RemovableFlash { get; private set; }

    /// <summary>Original image SHA-256, independent of subsequent card writes.</summary>
    public string RemovableFlashHash { get; private set; } = string.Empty;

    /// <summary>Player-facing filename of the inserted image.</summary>
    public string RemovableFlashName { get; private set; } = string.Empty;

    /// <summary>
    /// The original image hash of a card a restored checkpoint had inserted,
    /// or empty. Checkpoints keep a card's identity and bus state but not its
    /// contents, which belong to the card, not the device: the host inserts
    /// them again (<see cref="InsertRemovableFlash"/> with this hash continues
    /// the interrupted transfer) or ejects the card.
    /// </summary>
    public string PendingRemovableFlashHash { get; private set; } = string.Empty;

    /// <summary>Player-facing filename of the card a restored checkpoint had inserted, or empty.</summary>
    public string PendingRemovableFlashName { get; private set; } = string.Empty;

    /// <summary>Connect the external SPI chip-select pin, or disconnect the slot with -1.</summary>
    public void ConfigureRemovableFlash(int port = -1, int bit = 0, bool activeLow = true)
    {
        if (port is < -1 or > 5 || bit is < 0 or > 15)
        {
            throw new ArgumentOutOfRangeException(nameof(port));
        }
        if (port == -1)
        {
            EjectRemovableFlash();
        }
        _spi0SelectPort = port;
        _spi0SelectBit = bit;
        _spi0SelectActiveLow = activeLow;
        UpdateSpi0Selection();
    }

    /// <summary>
    /// Insert a private writable copy; source files are never modified. The
    /// card a restore is waiting for (same hash and size) continues its bus
    /// state; any other card is a fresh insertion.
    /// </summary>
    public void InsertRemovableFlash(ReadOnlySpan<byte> image, string hash, string name)
    {
        if (_spi0SelectPort < 0)
        {
            throw new InvalidOperationException("This device has no card slot.");
        }
        if (hash.Length != 64 || !hash.All(Uri.IsHexDigit) || Encoding.UTF8.GetByteCount(name) > 1024)
        {
            throw new InvalidDataException("Invalid card identity.");
        }
        if (image.Length is < 0x20000 or > 0x400000)
        {
            throw new InvalidDataException("Card images must be between 128 KiB and 4 MiB.");
        }
        var flash = new SpiFlash(image, removable: true) { MemoryType = 0x23 };
        if (_pendingCardBus is { } bus && string.Equals(hash, PendingRemovableFlashHash, StringComparison.OrdinalIgnoreCase)
            && image.Length == _pendingCardSize)
        {
            flash.CopyCommandState(bus);
            ClearPendingCard();
        }
        else
        {
            EjectRemovableFlash();
        }
        RemovableFlash = flash;
        RemovableFlashHash = hash;
        RemovableFlashName = name;
    }

    /// <summary>Remove the card (or forget the one a restore was waiting for) and discard the bus's pending response bytes.</summary>
    public void EjectRemovableFlash()
    {
        RemovableFlash = null;
        RemovableFlashHash = string.Empty;
        RemovableFlashName = string.Empty;
        ClearPendingCard();
        _spi0Receive.Clear();
        _spi0Command = false;
    }

    private bool HasRemovableFlashState => RemovableFlash is not null || _pendingCardBus is not null;

    private void ClearPendingCard()
    {
        PendingRemovableFlashHash = string.Empty;
        PendingRemovableFlashName = string.Empty;
        _pendingCardSize = 0;
        _pendingCardBus = null;
    }

    private readonly record struct RemovableFlashSlot(int Port, int Bit, bool ActiveLow, bool Selected, bool Command);

    private RemovableFlashSlot CaptureRemovableFlashSlot()
    {
        return new(_spi0SelectPort, _spi0SelectBit, _spi0SelectActiveLow, _spi0Selected, _spi0Command);
    }

    /// <summary>After a rejected restore, put back the slot's wiring and selection, card or not.</summary>
    private void RestoreRemovableFlashSlot(RemovableFlashSlot slot)
    {
        _spi0SelectPort = slot.Port;
        _spi0SelectBit = slot.Bit;
        _spi0SelectActiveLow = slot.ActiveLow;
        _spi0Selected = slot.Selected;
        _spi0Command = slot.Command;
    }

    /// <summary>After a rejected restore, put back the card that was inserted, contents and all.</summary>
    private void ReattachRemovableFlash(SpiFlash? card, string hash, string name)
    {
        if (card is null)
        {
            return;
        }
        ClearPendingCard();
        RemovableFlash = card;
        RemovableFlashHash = hash;
        RemovableFlashName = name;
    }

    private void UpdateSpi0Selection()
    {
        if (_spi0SelectPort < 0)
        {
            return;
        }
        uint address = (uint)(0x7860 + (_spi0SelectPort * 8));
        ushort mask = (ushort)(1 << _spi0SelectBit);
        bool high = (_memory[address + 2] & mask) == 0 || (_memory[address + 1] & mask) != 0;
        bool selected = high != _spi0SelectActiveLow;
        if (selected != _spi0Selected)
        {
            _spi0Command = false;
            _spi0Selected = selected;
            NfcReader?.Deselect();
        }
    }

    // The slot's wiring, the card's identity and the bus state; not the
    // contents. Reading leaves the card pending until the host inserts it.
    private void ArchiveRemovableFlash(SessionArchive archive)
    {
        int port = archive.I32(_spi0SelectPort);
        int bit = archive.I32(_spi0SelectBit);
        bool activeLow = archive.Boolean(_spi0SelectActiveLow);
        bool selected = archive.Boolean(_spi0Selected);
        bool command = archive.Boolean(_spi0Command);
        int size = archive.I32(RemovableFlash?.Data.Length ?? _pendingCardSize);
        if (port is < 0 or > 5 || bit is < 0 or > 15 || size < 0x20000 || size > 0x400000
            || (size & (size - 1)) != 0)
        {
            throw new InvalidDataException("Invalid removable flash state.");
        }
        string currentHash = RemovableFlash is null ? PendingRemovableFlashHash : RemovableFlashHash;
        string currentName = RemovableFlash is null ? PendingRemovableFlashName : RemovableFlashName;
        byte[] hash = archive.Reading ? new byte[32] : Convert.FromHexString(currentHash);
        archive.Values(hash);
        int nameLength = archive.I32(Encoding.UTF8.GetByteCount(currentName));
        if (nameLength is < 0 or > 1024)
        {
            throw new InvalidDataException("Invalid card filename length.");
        }
        byte[] name = archive.Reading ? new byte[nameLength] : Encoding.UTF8.GetBytes(currentName);
        archive.Values(name);
        SpiFlash bus = archive.Reading ? new SpiFlash() : RemovableFlash ?? _pendingCardBus!;
        bus.ArchiveCommand(archive);
        int count = archive.I32(_spi0Receive.Count);
        if (count is < 0 or > 8)
        {
            throw new InvalidDataException("Invalid SPI receive FIFO.");
        }
        byte[] pending = archive.Reading ? new byte[count] : _spi0Receive.ToArray();
        archive.Values(pending);
        if (archive.Reading)
        {
            EjectRemovableFlash();
            ConfigureRemovableFlash(port, bit, activeLow);
            _spi0Selected = selected;
            _spi0Command = command;
            foreach (byte value in pending)
            {
                _spi0Receive.Enqueue(value);
            }
            PendingRemovableFlashHash = Convert.ToHexString(hash);
            PendingRemovableFlashName = Encoding.UTF8.GetString(name);
            _pendingCardSize = size;
            _pendingCardBus = bus;
        }
    }
}
