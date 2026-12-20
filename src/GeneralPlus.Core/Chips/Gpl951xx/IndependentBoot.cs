// SPDX-License-Identifier: GPL-2.0-or-later
// Independently written high-level SPI/XIP boot loader. No vendor ROM bytes are included.
using System.Buffers.Binary;
using GeneralPlus.Core.External;

namespace GeneralPlus.Core.Chips.Gpl951xx;

internal static class IndependentBoot
{
    private const int EntryOffset = 0x7c;

    // FNV-1a fingerprint of the supported 8192-byte gpl951.bin, as used by
    // the native checkpoint header. A fingerprint contains no BIOS instructions.
    public const ulong ReferenceBootHash = 0xc35bda298f01d8ae;

    public static void Start(Gpl951xx machine)
    {
        ReadOnlySpan<byte> flash = machine.Bus.Flash.Data.Span;
        ReadOnlySpan<byte> signature = "GP-SPIF-HEADER--0123456789abcdef"u8;
        if (!SpiFlash.IsSupportedCapacity(flash.Length))
        {
            throw new InvalidDataException("Independent BIOS requires an SPI flash game image of a supported size.");
        }
        // Images without the SPI boot header may still run with the reference
        // BIOS: unsupported in this mode rather than invalid.
        if (!flash[..signature.Length].SequenceEqual(signature))
        {
            throw new NotSupportedException("Independent BIOS requires a GP-SPIF-HEADER SPI/XIP game image; use the reference BIOS.");
        }
        if (!flash.Slice(0x20, 4).SequenceEqual(flash.Slice(0x24, 4)))
        {
            throw new InvalidDataException("The SPI boot header's duplicated verification words disagree.");
        }

        uint entry = BinaryPrimitives.ReadUInt32LittleEndian(flash.Slice(EntryOffset, 4));
        if (entry < 0x9040 || entry > MemoryBus.AddressMask || (entry - 0x9000) * 2 >= flash.Length)
        {
            throw new InvalidDataException("The SPI boot entry must point into the mapped game image.");
        }

        // The cartridge startup owns RAM loading, peripheral configuration and
        // interrupt installation. Enter it directly with interrupts off and a
        // valid internal-RAM stack; do not copy a vendor handoff snapshot.
        machine.Cpu.State.Registers[0] = 0x27ff;
        machine.Cpu.SetProgramCounter(entry);
    }
}
