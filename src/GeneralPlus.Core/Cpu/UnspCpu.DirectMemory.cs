// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace GeneralPlus.Core.Cpu;

/// <summary>
/// Direct access to memory that has no access side effects, where the chip's
/// <see cref="UnspMemoryLayout"/> places it: internal RAM, the boot ROM (reads
/// only) and the unbanked XIP flash window.
/// Everything else goes through the bus callbacks.
/// </summary>
public sealed partial class UnspCpu
{
    // The layout's bounds as plain fields: the hot paths compare against them
    // without loading the layout object (Mono WebAssembly would reload and
    // null-check a field-held reference at every access).
    private readonly uint _ramEnd;
    private readonly uint _bootRomStart;
    private readonly uint _bootRomSize;
    private readonly uint _flashStart;
    private readonly uint _flashSize;
    // Code above this address is game code; below it, BIOS.
    private readonly uint _lastBiosAddress;
    // One bit per DirectPageSize-word page below DirectPageLimit, set where
    // RAM or the boot ROM lies: a read checks one field instead of three.
    private readonly ulong _directReadPages;
    // The flash window's start in the low half and its size in the high half.
    private readonly ulong _flashWindow;

    /// <summary>Words per page of <see cref="_directReadPages"/>; RAM and boot ROM bounds are multiples of it.</summary>
    internal const uint DirectPageSize = 0x400;
    /// <summary>RAM and the boot ROM lie below this address: 64 pages, one bit each.</summary>
    internal const uint DirectPageLimit = 64 * DirectPageSize;
    private const int DirectPageShift = 10;

    /// <summary>Where the chip places the memory this CPU maps directly.</summary>
    public UnspMemoryLayout Layout { get; }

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
        if ((uint)ram.Length < Layout.BootRomEnd)
        {
            // Direct reads skip bounds checks: every address they take is below the boot ROM's end.
            throw new ArgumentException($"Directly mapped RAM must cover the boot ROM, up to 0x{Layout.BootRomEnd:x}.", nameof(ram));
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
        // RAM and the boot ROM are plain words.
        if (address < DirectPageLimit && ((_directReadPages >> (int)(address >> DirectPageShift)) & 1) != 0
            && _directRam is ushort[] ram)
        {
            return Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ram), (nint)address);
        }
        // One load for both bounds of the flash window: start low, size high.
        ulong window = _flashWindow;
        uint flashWord = address - (uint)window;
        if (flashWord < (uint)(window >> 32) && _directFlash is byte[] flash)
        {
            // The offset is even and the size a power of two, so both bytes
            // lie inside the image.
            int offset = (int)((flashWord * 2) & _directFlashMask);
            return BinaryPrimitives.ReadUInt16LittleEndian(
                MemoryMarshal.CreateReadOnlySpan(ref Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(flash), offset), 2));
        }
        return ReadBeyondDirectMemory(address);
    }

    /// <summary>A word of external memory on chips that map it as plain words, or a bus read.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private ushort ReadBeyondDirectMemory(uint address)
    {
        // As internal RAM, external memory is read through the bus while direct reads are suspended.
        if (address >= _externalStart && _directRam is { } memory)
        {
            uint word = CodeWord(address);
            return word - _externalStart < _externalWords ? memory[word] : (ushort)0;
        }
        _busAccess = true;
        return _bus.Read(address);
    }

    /// <summary>
    /// Read a word of the directly mapped flash window without the bus; false for any other
    /// address. Unlike <see cref="ReadMemory"/>, this never counts as a bus access.
    /// </summary>
    internal bool TryPeekFlash(uint address, out ushort value)
    {
        ulong window = _flashWindow;
        uint flashWord = address - (uint)window;
        if (flashWord < (uint)(window >> 32) && _directFlash is byte[] flash)
        {
            value = BinaryPrimitives.ReadUInt16LittleEndian(flash.AsSpan((int)((flashWord * 2) & _directFlashMask), 2));
            return true;
        }
        value = 0;
        return false;
    }

    /// <summary>Write a 22-bit word address, directly for RAM above decoded code when permitted.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void WriteMemory(uint address, ushort value)
    {
        if (address - _directWriteStart < _ramEnd - _directWriteStart && DirectRamWrites && _directRam is { } ram)
        {
            Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(ram), (nint)address) = value;
            return;
        }
        WriteBeyondDirectMemory(address, value);
    }

    /// <summary>A word of RAM among decoded code, which ends a block only when it changes that code, or a bus write.</summary>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private void WriteBeyondDirectMemory(uint address, ushort value)
    {
        if (address < _directWriteStart && DirectRamWrites && _directRam is { } ram)
        {
            if (ram[address] != value)
            {
                ram[address] = value;
                OnCodeMemoryChanged(address);
            }
            return;
        }
        _busAccess = true;
        _bus.Write(address, value);
    }
}
