// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// Serial flash on the SPI controller, on boards that boot from it. The program keeps its
// progress in the same chip, so a save holds the sectors that differ from the original image.
public sealed partial class Gpl162xx
{
    private const int FlashSelect = 1 << 4; // Port B, active low.
    // The internal ROM looks for its program here first. It tries pin 8 next, and boards with a
    // second chip, a flash or a radio, select that one there.
    private const int ServicesFlashSelect = 1 << 3;
    private const int FlashSector = 4096;
    private const int FlashRecord = sizeof(int) + FlashSector;

    /// <summary>The most bytes <see cref="CaptureFlashChanges"/> returns: every sector of the largest chip.</summary>
    internal const int MaximumFlashChanges = SpiFlash.MaximumCapacity / FlashSector * FlashRecord;

    private readonly SpiFlash? _flash;
    // Those written since the image was loaded, some perhaps with what they held before.
    private readonly SortedSet<int> _writtenSectors = [];
    private bool _flashAddressed;
    private int _heldFlashBytes;

    /// <summary>The start of a serial flash image: "GPspispisp" with the bytes of each word swapped.</summary>
    internal static ReadOnlySpan<byte> SerialFlashSignature => "PGpssiipps"u8;

    private bool FlashSelected => (DrivenLow(1) & (_services is null ? FlashSelect : ServicesFlashSelect)) != 0;

    /// <summary>The flash sectors that differ from the original image, each as its index and contents; empty without a flash.</summary>
    public byte[] CaptureFlashChanges()
    {
        if (_flash is null || _writtenSectors.Count == 0)
        {
            return [];
        }
        using var changes = new MemoryStream();
        Span<byte> index = stackalloc byte[sizeof(int)];
        foreach (int sector in _writtenSectors)
        {
            ReadOnlySpan<byte> contents = _flash.Data.Span.Slice(sector * FlashSector, FlashSector);
            if (!contents.SequenceEqual(_image.Span.Slice(sector * FlashSector, FlashSector)))
            {
                BinaryPrimitives.WriteInt32LittleEndian(index, sector);
                changes.Write(index);
                changes.Write(contents);
            }
        }
        return changes.ToArray();
    }

    /// <summary>
    /// Puts saved sectors into the flash of a chip that has not run yet. It still has to boot from
    /// them or restore a checkpoint: firmware saved while it rewrites its boot sector can only resume.
    /// </summary>
    /// <exception cref="InvalidDataException">The sectors are incomplete, out of order or outside the flash.</exception>
    internal void LoadFlashChanges(ReadOnlySpan<byte> changes)
    {
        if (changes.IsEmpty)
        {
            return;
        }
        if (_flash is null || changes.Length % FlashRecord != 0)
        {
            throw new InvalidDataException("Invalid flash sectors in the save.");
        }
        byte[] contents = _image.ToArray();
        int previous = -1;
        for (; !changes.IsEmpty; changes = changes[FlashRecord..])
        {
            int sector = BinaryPrimitives.ReadInt32LittleEndian(changes);
            if (sector <= previous || sector >= contents.Length / FlashSector)
            {
                throw new InvalidDataException("Saved flash sectors must be ordered and within the flash.");
            }
            changes[sizeof(int)..FlashRecord].CopyTo(contents.AsSpan(sector * FlashSector));
            _writtenSectors.Add(sector);
            previous = sector;
        }
        _flash.LoadPersistentImage(contents);
    }

    private SpiFlash CreateFlash(ReadOnlySpan<byte> image)
    {
        if (!SpiFlash.IsSupportedCapacity(image.Length))
        {
            throw new InvalidDataException("Expected 1 to 32 MiB of serial flash in a power of two.");
        }
        return new SpiFlash(image) { ContentsChanged = NoteWrittenSectors };
    }

    private void NoteWrittenSectors(int start, int count)
    {
        // Loading a save replaces the whole contents and names its sectors itself.
        if (count == _image.Length)
        {
            return;
        }
        for (int sector = start / FlashSector; sector <= (start + count - 1) / FlashSector; sector++)
        {
            _writtenSectors.Add(sector);
        }
    }

    /// <summary>Where the boot header puts the loader, and its length.</summary>
    private static (uint Destination, int Words) FindSerialLoader(SpiFlash flash)
    {
        ReadOnlySpan<byte> image = flash.Data.Span;
        if (!image.StartsWith(SerialFlashSignature))
        {
            throw new InvalidDataException("Missing GPspispisp boot header.");
        }
        uint destination = BinaryPrimitives.ReadUInt32LittleEndian(image[0x14..]);
        // The serial header counts contiguous 512-byte pages, with no NAND spare area.
        int words = BinaryPrimitives.ReadUInt16LittleEndian(image[0x18..]) * 256;
        if (words == 0 || words > image.Length / 2 || destination < ExternalStart || destination > BankWindowStart - words)
        {
            throw new InvalidDataException("Serial boot block exceeds the image or external RAM.");
        }
        return (destination, words);
    }

    /// <summary>Copies the loader into RAM, as the internal boot ROM does.</summary>
    private uint LoadSerialFlash(SpiFlash flash, uint destination, int words)
    {
        MemoryMarshal.Cast<byte, ushort>(flash.Data.Span)[..words].CopyTo(_memory.AsSpan((int)destination));
        return EnterLoader(destination);
    }

    private byte TransferToFlash(SpiFlash flash, byte sent)
    {
        if (!FlashSelected)
        {
            return byte.MaxValue;
        }
        if (_flashAddressed)
        {
            return flash.Transfer(sent);
        }
        flash.Begin(sent);
        _flashAddressed = true;
        return 0;
    }

    /// <summary>
    /// Whether a byte sent by DMA has to wait for the receive buffer. On the chip, paired channels
    /// take turns, so a read never overruns the buffer. Here the sending one runs to its end first,
    /// and what it clocks out of the flash beyond the buffer waits until the bytes before are read.
    /// </summary>
    private bool HoldsFlashDma => _flashAddressed && _flash is { Answering: true } && _spiReceived.Count == SpiFifoBytes;

    private void ArchiveFlash(SessionArchive archive, SpiFlash flash)
    {
        _flashAddressed = archive.Boolean(_flashAddressed);
        flash.ArchiveCommand(archive);
        _heldFlashBytes = archive.I32(_heldFlashBytes);
        if (_heldFlashBytes < 0)
        {
            throw new InvalidDataException("Invalid SPI transfer.");
        }
    }
}
