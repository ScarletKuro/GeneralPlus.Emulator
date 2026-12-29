// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// The video RAM at 0x7100-0x71FF. Bank 0 holds the text layers' line movement, bank 1 the
/// cosine and sine that turn and zoom text layer 3.
/// </summary>
/// <remarks>
/// The line widths after it, at 0x7200, have no second bank: firmware leaves the register at
/// the sprite memory's bank 1 when it writes them.
/// </remarks>
public sealed partial class Gpl162xx
{
    private const uint LineTables = 0x7100;
    private const uint LineTablesEnd = 0x71ff;
    private const uint VideoRamBank = 0x707e;
    private readonly ushort[] _rotationTable = new ushort[LineTablesEnd - LineTables + 1];

    private bool RotationTableSelected => (_memory[VideoRamBank] & 1) != 0;

    private void MapLineTables(RegisterMap map)
    {
        map.MapRead(LineTables, LineTablesEnd, ReadLineTables);
        map.MapWrite(LineTables, LineTablesEnd, (address, old, value) =>
        {
            if (RotationTableSelected)
            {
                _memory[address] = old;
                _rotationTable[address - LineTables] = value;
            }
        });
    }

    private ushort ReadLineTables(uint address)
    {
        return RotationTableSelected ? _rotationTable[address - LineTables] : _memory[address];
    }
}
