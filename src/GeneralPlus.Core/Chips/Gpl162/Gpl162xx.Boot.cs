// SPDX-License-Identifier: GPL-2.0-or-later
// NAND boot and the ROM window derived from MAME generalplus_gpl162xx_soc.cpp and
// generalplus_gpl16250_nand.cpp, BSD-3-Clause, copyright David Haywood.
using System.Buffers.Binary;
using System.Runtime.InteropServices;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// How the chip starts: from a ROM on its external bus, which it executes in
/// place, or by copying a loader from NAND or serial flash into RAM.
/// </summary>
public sealed partial class Gpl162xx
{
    // The loader fits in 12K words. Later code uses stack and vector storage up to 0x6fff.
    private const int BootRamWords = 0x3000;
    // Without an internal ROM, the CPU sees these words of the external one, reset vector included.
    private const int RomMirrorStart = 0x8000;
    private const int RomMirrorEnd = 0x10000;
    // Larger ROMs consist of parts, each as much as the external bus shows at once.
    private const int SmallestRomBank = 8 * 1024 * 1024;
    private const int LargestRomBank = 16 * 1024 * 1024;
    private const int MaximumRomBanks = 16;

    /// <summary>The largest parallel ROM a board can connect, in bytes.</summary>
    public const int MaximumRomSize = MaximumRomBanks * SmallestRomBank;

    private const int ResetVector = 0xfff7;

    /// <summary>
    /// Whether a ROM of this many bytes holds the vectors and fits the external bus, at
    /// once or in parts; a larger one is a multiple of 8 MiB, up to 128 MiB.
    /// </summary>
    public static bool IsSupportedRomSize(long size) => size <= SmallestRomBank
        ? size >= 2 * RomMirrorEnd && size % 2 == 0
        : size <= MaximumRomSize && size % SmallestRomBank == 0;

    /// <summary>
    /// Whether the chip could start from this ROM: its reset vector leads into the
    /// words the CPU sees, and so does every interrupt vector that is set. A ROM
    /// has no other mark, so unrelated data can pass by chance.
    /// </summary>
    /// <remarks>Words in a known board's scrambled order count as what the chip reads.</remarks>
    public static bool CanStartFrom(ReadOnlySpan<byte> image) => ParallelRomEncoding.Key(image) is not null;

    /// <summary>
    /// Whether the vectors are valid once each word is decoded. Decoding can turn blank
    /// words into an address, so an image without any vector is refused first; a single
    /// blank word may be an encoded one.
    /// </summary>
    internal static bool HasValidVectors(ReadOnlySpan<byte> image, Func<ushort, ushort> decode)
    {
        if (!IsSupportedRomSize(image.Length))
        {
            return false;
        }
        ReadOnlySpan<byte> vectors = image[(2 * (ResetVector - 1))..(2 * RomMirrorEnd)];
        if (!vectors.ContainsAnyExcept((byte)0) || !vectors.ContainsAnyExcept((byte)0xff))
        {
            return false;
        }
        for (int vector = ResetVector - 1; vector < RomMirrorEnd; vector++)
        {
            ushort target = decode(BinaryPrimitives.ReadUInt16LittleEndian(image[(2 * vector)..]));
            bool unused = vector != ResetVector && target is 0 or 0xffff;
            if (!unused && target is < RomMirrorStart or >= ResetVector - 1)
            {
                return false;
            }
        }
        return true;
    }

    private void LoadRom(ReadOnlySpan<byte> image)
    {
        if (!IsSupportedRomSize(image.Length))
        {
            throw new InvalidDataException("Expected a ROM image from 128 KiB to 8 MiB, or a multiple of 8 MiB up to 128 MiB.");
        }
        ReadOnlySpan<ushort> words = image.Length <= SmallestRomBank
            ? RomWords(0, image.Length / 2) : RomWords(_romBank * (_romBankSize / 2), _romBankSize / 2);
        words[RomMirrorStart..RomMirrorEnd].CopyTo(_memory.AsSpan(RomMirrorStart));
        words.CopyTo(_memory.AsSpan((int)ExternalStart));
    }

    /// <summary>Words of the ROM, which are little-endian in the image, as on every supported host.</summary>
    private ReadOnlySpan<ushort> RomWords(int start, int count)
        => MemoryMarshal.Cast<byte, ushort>(_image.Span).Slice(start, count);

    /// <summary>Does what the internal loader would with a NAND.</summary>
    private uint LoadFromNand(SmallPageNand nand)
    {
        ReadOnlySpan<byte> header = nand.Data(0);
        // Word-swapped GPnandnand signature on the 8-bit bus.
        if (!header.StartsWith(SmallPageNand.Signature))
        {
            throw new InvalidDataException("Missing GPnandnand boot header.");
        }
        uint destination = BinaryPrimitives.ReadUInt32LittleEndian(header[0x14..]);
        int pages = BinaryPrimitives.ReadUInt16LittleEndian(header[0x18..]);
        const int words = SmallPageNand.DataSize / 2;
        if (pages == 0 || pages > nand.PageCount || destination >= BootRamWords || destination + pages * words > BootRamWords)
        {
            throw new InvalidDataException("NAND boot block exceeds the image or internal loader RAM.");
        }
        for (int page = 0; page < pages; page++)
        {
            ReadOnlySpan<byte> data = nand.Data(page);
            for (int i = 0; i < words; i++)
            {
                _memory[destination + page * words + i] = BinaryPrimitives.ReadUInt16LittleEndian(data[(2 * i)..]);
            }
        }
        return EnterLoader(destination);
    }

    private uint LoadSerialFlash(SpiFlash flash)
    {
        ReadOnlySpan<byte> image = flash.Data.Span;
        if (CartridgeFile.DetectFormat(image) != CartridgeFormat.SerialFlash)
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
        MemoryMarshal.Cast<byte, ushort>(image)[..words].CopyTo(_memory.AsSpan((int)destination));
        return EnterLoader(destination);
    }

    private uint EnterLoader(uint destination)
    {
        Array.Copy(_memory, (int)destination + 5, _memory, 0x7820, 5);
        // Internal ROM dispatches each interrupt through a two-word jump in high RAM.
        _memory[0xfff6] = 0x6fec;
        for (int line = 0; line < 8; line++)
        {
            _memory[0xfff8 + line] = (ushort)(0x6ff0 + line * 2);
        }
        return destination + 0x20;
    }
}
