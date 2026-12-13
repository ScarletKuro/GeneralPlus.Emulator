// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Hardware;

public sealed partial class Gpl951xx
{
    private void MapSpi0Registers(RegisterMap map)
    {
        // The unconnected external bus still clocks its pulled-up input into
        // the receive FIFO. No accessory is selected or synthesized here.
        map.MapRead(0x7941, static _ => 0);
        map.MapRead(0x7943, _ => (ushort)Math.Min(7, (int)_memory[0x7943]));
        map.MapWrite(0x7940, (_, _, _) => _memory[0x7943] = 0);
        map.MapWrite(0x7942, (_, _, _) =>
        {
            _memory[0x7943] = (ushort)Math.Min(8, _memory[0x7943] + 1);
            _memory[0x7944] = 0xffff;
        });
        map.MapRead(0x7944, _ =>
        {
            if (_memory[0x7943] != 0)
            {
                _memory[0x7943]--;
            }
            return _memory[0x7944];
        });
    }
}
