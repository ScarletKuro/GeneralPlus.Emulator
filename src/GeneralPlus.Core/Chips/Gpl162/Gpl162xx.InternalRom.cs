// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

// The boot mode pins select what the CPU sees from 0x8000 to 0xffff. On most boards that is the
// external ROM, whatever P_MAPSEL says: firmware there writes the register and still reads its own
// data from 0x8000. With both pins low it is the internal ROM, except for the end of the area,
// which shows the external ROM with the vectors; P_MAPSEL sets how much.
public sealed partial class Gpl162xx
{
    private const uint BootAreaSize = 0x7816;

    private bool _showsInternalRom;

    // The guide's table for the register's three bits, in words.
    private static ReadOnlySpan<int> BootAreaWords => [0x800, 0x1000, 0x1800, 0x2000, 0x2800, 0x3000, 0x4000, 0x8000];

    /// <summary>Connects the boot mode pins so that the chip's internal ROM stays visible below the external one's boot code.</summary>
    public void ShowInternalRom()
    {
        if (!_readOnlyExternal || _romBlocks.Length != 0)
        {
            throw new InvalidOperationException("Only a board that starts from a parallel ROM without shared address pins shows the internal ROM.");
        }
        _showsInternalRom = true;
        ResizeBootArea();
    }

    /// <summary>Fills the area the CPU starts from.</summary>
    private void ShowBootArea()
    {
        Span<ushort> area = _memory.AsSpan(RomMirrorStart..RomMirrorEnd);
        ReadOnlySpan<ushort> external = _memory.AsSpan((int)ExternalStart + RomMirrorStart, area.Length);
        if (_showsInternalRom)
        {
            int start = area.Length - BootAreaWords[_memory[BootAreaSize] & 7];
            InternalRom.CopyTo(area[..start]);
            area = area[start..];
            external = external[start..];
        }
        external.CopyTo(area);
    }

    private void ResizeBootArea()
    {
        if (_showsInternalRom)
        {
            ShowBootArea();
            _loops.Cancel();
            Cpu.InvalidateDecodedBlocks();
        }
    }
}
