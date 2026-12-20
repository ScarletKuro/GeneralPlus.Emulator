// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Chips.Gpl951xx;

public sealed partial class Gpl951xx
{
    /// <summary>Physical capacitive channels touched by the host; released on reset.</summary>
    public ushort CapacitiveTouchMask { get; set; }

    private ulong TouchPeriod => (ulong)Math.Max(1, (int)_memory[0x7ac3] + 1)
        * (ulong)Math.Max(1, (int)_memory[0x7ac2] + 1) * 32;

    private ulong TicksUntilTouchEdge()
    {
        return (_memory[0x7ac0] & 1) != 0 ? TouchPeriod - Cycles % TouchPeriod : ulong.MaxValue;
    }

    private void AdvanceTouch(ulong previous)
    {
        if ((_memory[0x7ac0] & 1) == 0 || previous / TouchPeriod == Cycles / TouchPeriod)
        {
            return;
        }
        int channel = _memory[0x7ac1] & 15;
        _memory[0x7ac9] = (CapacitiveTouchMask & (1 << channel)) != 0 ? (ushort)110 : (ushort)100;
        _memory[0x7ac8] = 1;
        _memory[0x7ac5] |= 1;
        _memory[0x7ac0] &= 0xfffe;
    }

    private void MapTouchRegisters(RegisterMap map)
    {
        map.MapWrite(0x7ac5, (address, old, value) =>
        {
            ClearWrittenBits(address, old, value);
            UpdateInterrupts();
        });
        map.MapWrite(0x7ac9, (address, old, _) => _memory[address] = old);
        map.MapRead(0x7ac9, address =>
        {
            _memory[0x7ac8] = 0;
            return _memory[address];
        });
    }
}
