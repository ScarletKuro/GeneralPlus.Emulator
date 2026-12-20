// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class Gpl951xx
{
    private void MapSpi0Registers(RegisterMap map)
    {
        map.MapRead(0x7941, static _ => 0);
        map.MapRead(0x7943, _ => RemovableFlash is null
            ? (ushort)Math.Min(7, (int)_memory[0x7943]) : (ushort)Math.Min(7, _spi0Receive.Count));
        map.MapWrite(0x7940, (_, _, _) =>
        {
            _memory[0x7943] = 0;
            _spi0Receive.Clear();
        });
        map.MapWrite(0x7942, (_, _, value) =>
        {
            byte received = 255;
            UpdateSpi0Selection();
            if (RemovableFlash is { } flash && _spi0Selected)
            {
                if (!_spi0Command)
                {
                    flash.Begin((byte)value);
                    _spi0Command = true;
                }
                else
                {
                    received = flash.Transfer((byte)value);
                }
            }
            if (RemovableFlash is not null && _spi0Receive.Count < 8)
            {
                _spi0Receive.Enqueue(received);
            }
            _memory[0x7943] = (ushort)Math.Min(8, _memory[0x7943] + 1);
            _memory[0x7944] = RemovableFlash is null ? ushort.MaxValue : received;
        });
        map.MapRead(0x7944, _ =>
        {
            if (_memory[0x7943] != 0)
            {
                _memory[0x7943]--;
            }
            return RemovableFlash is null ? _memory[0x7944]
                : _spi0Receive.TryDequeue(out byte value) ? value : (ushort)255;
        });
        map.MapRead(0x7945, _ => (ushort)(_memory[0x7945]
            | (RemovableFlash is not null && _spi0Receive.Count == 8 ? 8 : 0)));
    }
}
