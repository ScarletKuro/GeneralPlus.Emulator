// SPDX-License-Identifier: GPL-2.0-or-later
// Bank pins of the first supported board from MAME generalplus_gpl16250_rom.cpp,
// BSD-3-Clause, copyright David Haywood.

namespace GeneralPlus.Core.Chips.Gpl162;

// Boards with a ROM larger than the external bus reaches drive its upper address
// lines from GPIO pins, so the whole bus shows another part of it at once.
public sealed partial class Gpl162xx
{
    private PortPin[] _romBankPins = [];
    private int _romBank;
    private int _romBankSize = SmallestRomBank;

    /// <summary>The part of the ROM the external bus shows.</summary>
    public int RomBank => _romBank;

    /// <summary>How many parts a ROM larger than 8 MiB has; 1 for others.</summary>
    public int RomBankCount => _readOnlyExternal ? Math.Max(1, _image.Length / _romBankSize) : 1;

    /// <summary>
    /// Wires the ROM's top address lines to pins. The chip drives the others, so the size of
    /// a part follows from their number: 8 or 16 MiB.
    /// </summary>
    /// <param name="pins">The pins, lowest address line first.</param>
    public void ConnectRomBanks(params ReadOnlySpan<PortPin> pins)
    {
        if (RomBankCount == 1)
        {
            throw new InvalidOperationException("Only a ROM larger than 8 MiB has bank pins.");
        }
        foreach (PortPin pin in pins)
        {
            CheckPin(pin, nameof(pins));
        }
        bool large = _image.Length >> pins.Length >= LargestRomBank && _image.Length % LargestRomBank == 0;
        int size = large ? LargestRomBank : SmallestRomBank;
        _romBankPins = pins.ToArray();
        if (size != _romBankSize)
        {
            _romBankSize = size;
            SetExternalWords((uint)size / 2);
            LoadRom(_image.Span);
        }
        UpdateRomBank();
    }

    /// <summary>Shows the part of the ROM the pins select, starting in part 0.</summary>
    /// <remarks>
    /// The board pulls lines the chip does not drive low, and wins over the input's own pull:
    /// firmware makes the pins inputs pulled high while it runs from part 0.
    /// </remarks>
    private void UpdateRomBank()
    {
        if (_romBankPins.Length == 0)
        {
            return;
        }
        int bank = 0;
        for (int line = 0; line < _romBankPins.Length; line++)
        {
            bank |= ((DrivenHigh(_romBankPins[line].Port) >> _romBankPins[line].Bit) & 1) << line;
        }
        bank %= RomBankCount;
        if (bank != _romBank)
        {
            _romBank = bank;
            LoadRom(_image.Span);
            _loops.Cancel();
            Cpu.InvalidateDecodedBlocks();
        }
    }

    /// <summary>The pins of a port that the chip drives high.</summary>
    private int DrivenHigh(int port) => _memory[PortData(port) + 1] & _memory[PortData(port) + 2];

    /// <summary>The pins of a port that the chip drives low.</summary>
    private int DrivenLow(int port) => ~_memory[PortData(port) + 1] & _memory[PortData(port) + 2];

    private static void CheckPin(PortPin pin, string name)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)pin.Port, (uint)PortCount, name);
        ArgumentOutOfRangeException.ThrowIfGreaterThan((uint)pin.Bit, 15u, name);
    }
}
