// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

// RAM on the chip select after the ROM's. Firmware copies its program there and
// draws its pictures into it.
public sealed partial class Gpl162xx
{
    private const uint RomSelect = 0x7820;
    // CS0 shows up to 256 pages of 64K words.
    private const int LargestRomWindow = 32 * 1024 * 1024;

    /// <summary>The most RAM a board can have next to its ROM, in bytes: what one chip select reaches.</summary>
    public const int MaximumExternalRamSize = 8 * 1024 * 1024;

    private readonly uint _externalRamWords;
    // Where the RAM starts while the window shows the whole ROM.
    private readonly uint _ramBehindRom;
    private uint _externalRamStart;

    /// <summary>The words of RAM a board adds.</summary>
    private static uint ExternalRamWords(int size, int romSize, CartridgeFormat format)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(size);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(size, MaximumExternalRamSize);
        if (size != 0 && (format != CartridgeFormat.Rom || romSize > LargestRomWindow))
        {
            throw new ArgumentException("Only a board that starts from a ROM of up to 32 MiB can add RAM.", nameof(size));
        }
        return (uint)size / 2;
    }

    // CS1 follows CS0. The high byte of CS0 counts 64K-word pages minus one.
    // Before firmware configures the bus, expose the whole ROM.
    private void MapExternalRam()
    {
        ushort control = _memory[RomSelect];
        uint pages = ((uint)control >> 8) + 1;
        uint start = control == 0 ? _ramBehindRom
            : Math.Min(_ramBehindRom, ExternalStart + (pages * 0x10000));
        if (start == _externalRamStart)
        {
            return;
        }

        // All bus masters share the flat memory. The old and new RAM windows can overlap.
        ExternalRam.CopyTo(_memory.AsSpan((int)start));
        if (start < _externalRamStart)
        {
            _memory.AsSpan((int)(start + _externalRamWords), (int)(_externalRamStart - start)).Clear();
        }
        else
        {
            Span<ushort> exposed = _memory.AsSpan((int)_externalRamStart, (int)(start - _externalRamStart));
            int offset = (int)(_externalRamStart - ExternalStart);
            int count = Math.Clamp((_image.Length / 2) - offset, 0, exposed.Length);
            if (count != 0)
            {
                RomWords(offset, count).CopyTo(exposed);
            }
            exposed[count..].Clear();
        }
        _externalRamStart = start;
        SetExternalWords(start + _externalRamWords - ExternalStart);
        SelectCodeBank();
        _loops.Cancel();
        Cpu.InvalidateDecodedBlocks();
    }

    private bool IsExternalRam(uint physical) => physical - _externalRamStart < _externalRamWords;

    private Span<ushort> ExternalRam => _memory.AsSpan((int)_externalRamStart, (int)_externalRamWords);
}
