// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Direct access to memory that has no access side effects: internal RAM
/// below 0x7000, the boot ROM at 0x8000-0x8fff (reads only) and the unbanked
/// XIP flash window from 0x9000 to 0x1fffff.
/// Everything else goes through the bus callbacks.
/// </summary>
public sealed partial class UnspCpu
{
    internal const uint DirectRamLimit = 0x7000;
    internal const uint BootRomStart = 0x8000;
    internal const uint BootRomEnd = 0x9000;
    internal const uint FlashWindowStart = 0x9000;
    internal const uint FlashWindowEnd = 0x200000;

    private ushort[]? _directRam;
    private ushort[]? _suspendedRam;
    private byte[]? _directFlash;
    private uint _directFlashMask;

    /// <summary>
    /// Whether RAM writes may bypass the bus. The owner disables this while
    /// it needs to observe every write.
    /// </summary>
    internal bool DirectRamWrites { get; set; } = true;

    /// <summary>
    /// Map RAM words and the flash image for direct access. The arrays must be
    /// the ones the bus reads and writes, with flash a power-of-two size.
    /// </summary>
    internal void MapDirectMemory(ushort[] ram, byte[] flash)
    {
        if (flash.Length != 0 && (flash.Length < 2 || !BitOperations.IsPow2(flash.Length)))
        {
            throw new ArgumentException("Directly mapped flash must be a power-of-two size of at least two bytes.", nameof(flash));
        }
        if (ram.Length < BootRomEnd)
        {
            // Direct reads skip bounds checks: every address they take is below BootRomEnd.
            throw new ArgumentException("Directly mapped RAM must cover the boot ROM, up to 0x9000.", nameof(ram));
        }
        _suspendedRam = null;
        _directRam = ram;
        _directFlash = flash.Length == 0 ? null : flash;
        _directFlashMask = (uint)flash.Length - 1;
        _decodedFlashSectors = new bool[Math.Max(flash.Length >> FlashSectorShift, 1)];
    }

    /// <summary>
    /// Send RAM and boot ROM reads through the bus, so the owner can observe
    /// them, until <see cref="ResumeDirectRamReads"/>. Writes follow
    /// <see cref="DirectRamWrites"/>, which the owner clears as well.
    /// </summary>
    internal void SuspendDirectRamReads()
    {
        if (_directRam is not null)
        {
            _suspendedRam = _directRam;
            _directRam = null;
        }
    }

    internal void ResumeDirectRamReads()
    {
        if (_suspendedRam is not null)
        {
            _directRam = _suspendedRam;
            _suspendedRam = null;
        }
    }

    /// <summary>Read a 22-bit word address, directly when the memory has no side effects.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadMemory(uint address)
    {
        // RAM below 0x7000 and the boot ROM at 0x8000-0x8fff are plain words.
        if ((address < DirectRamLimit || address - BootRomStart < BootRomEnd - BootRomStart) && _directRam is ushort[] ram)
        {
            return Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ram), (nint)address);
        }
        if (address - FlashWindowStart < FlashWindowEnd - FlashWindowStart && _directFlash is byte[] flash)
        {
            // The offset is even and the size a power of two, so both bytes
            // lie inside the image.
            int offset = (int)(((address - FlashWindowStart) * 2) & _directFlashMask);
            return BinaryPrimitives.ReadUInt16LittleEndian(
                MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(flash), offset), 2));
        }
        _busAccess = true;
        return _bus.Read(address);
    }

    /// <summary>Write a 22-bit word address, directly for RAM when permitted.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteMemory(uint address, ushort value)
    {
        if (address < DirectRamLimit && DirectRamWrites && _directRam is { } ram)
        {
            Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ram), (nint)address) = value;
            return;
        }
        _busAccess = true;
        _bus.Write(address, value);
    }
}
