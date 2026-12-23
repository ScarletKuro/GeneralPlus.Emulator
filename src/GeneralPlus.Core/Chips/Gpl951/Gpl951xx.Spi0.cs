// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951;

public sealed partial class Gpl951xx
{
    private void MapSpi0Registers(RegisterMap map)
    {
        map.MapRead(0x7941, static _ => 0);
        map.MapRead(0x7943, _ => !HasSpi0Device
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
            else if (NfcReader is { } reader && _spi0Selected)
            {
                received = reader.Transfer((byte)value);
            }
            if (HasSpi0Device && _spi0Receive.Count < 8)
            {
                _spi0Receive.Enqueue(received);
            }
            _memory[0x7943] = (ushort)Math.Min(8, _memory[0x7943] + 1);
            _memory[0x7944] = !HasSpi0Device ? ushort.MaxValue : received;
        });
        map.MapRead(0x7944, _ =>
        {
            if (_memory[0x7943] != 0)
            {
                _memory[0x7943]--;
            }
            return !HasSpi0Device ? _memory[0x7944]
                : _spi0Receive.TryDequeue(out byte value) ? value : (ushort)255;
        });
        map.MapRead(0x7945, _ => (ushort)(_memory[0x7945]
            | (HasSpi0Device && _spi0Receive.Count == 8 ? 8 : 0)));
    }

    private bool HasSpi0Device => RemovableFlash is not null || NfcReader is not null;
}
