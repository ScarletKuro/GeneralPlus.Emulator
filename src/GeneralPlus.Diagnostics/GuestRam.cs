// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Diagnostics;

/// <summary>Reads any chip's plain RAM without side effects.</summary>
public static class GuestRam
{
    /// <summary>The word at a RAM address below the CPU layout's <c>RamEnd</c>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The address is not plain RAM.</exception>
    public static ushort Read(IMachine machine, uint address)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(address, machine.Cpu.Layout.RamEnd);
        return machine switch
        {
            Gpl951xx chip => chip.Bus.Memory[address],
            Gpl16238B chip => chip.Read(address),
            _ => throw new NotSupportedException("This machine's RAM cannot be read.")
        };
    }

    /// <summary>A copy of all plain RAM.</summary>
    public static ushort[] Copy(IMachine machine)
    {
        var words = new ushort[machine.Cpu.Layout.RamEnd];
        for (uint address = 0; address < words.Length; address++)
        {
            words[address] = Read(machine, address);
        }
        return words;
    }
}
