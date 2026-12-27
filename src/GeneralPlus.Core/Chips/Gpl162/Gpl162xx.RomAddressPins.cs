// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

// The external bus's upper address lines A18-A23 share pins with IOD10-IOD15, and a register
// chooses for each which of the two the pin carries. A board with a ROM on all of them can
// show a game anywhere in it at the start of external memory: the program takes the lines
// above the game's size over as GPIO and sets them to the game's place.
public sealed partial class Gpl162xx
{
    private const uint AddressControl = 0x7841;
    private const int FirstAddressEnable = 3;
    private const int AddressPinPort = 3;
    private const int FirstAddressPin = 10;
    private const int AddressPins = 6;
    private const int AddressPinMask = (1 << AddressPins) - 1;
    // What one setting of the shared lines spans: A0-A17.
    private const int RomBlockWords = 1 << 18;

    // The ROM block each block of external memory shows; empty on boards without shared lines.
    private int[] _romBlocks = [];

    /// <summary>
    /// Wires the ROM's address lines from A18 to the pins they share with IOD10-IOD15.
    /// Without this, those lines always carry the address.
    /// </summary>
    public void ConnectRomAddressPins()
    {
        if (!_readOnlyExternal || _image.Length % (2 * RomBlockWords) != 0)
        {
            throw new InvalidOperationException("Only a ROM of whole 512 KiB blocks can use the shared address pins.");
        }
        if (_romBankPins.Length != 0)
        {
            throw new InvalidOperationException("The board already selects the ROM's bank with other pins.");
        }
        if (_image.Length > SmallestRomBank)
        {
            _externalWords = LargestRomBank / 2;
        }
        _romBlocks = new int[Math.Min((int)_externalWords, _image.Length / 2) / RomBlockWords];
        ResetRomBlocks();
        UpdateRomBlocks();
    }

    /// <summary>All lines carry the address, so external memory shows the ROM from its start.</summary>
    private void ResetRomBlocks()
    {
        if (_romBlocks.Length == 0)
        {
            return;
        }
        // The reset value is not documented; firmware could not start with the lines off.
        _memory[AddressControl] = AddressPinMask << FirstAddressEnable;
        _blocksBeforeMove = null;
        _cachedLineStart = 0;
        ShowRomBlocks();
    }

    /// <summary>Shows what the restored registers select, with the line the CPU was in.</summary>
    private void ResumeRomBlocks()
    {
        if (_romBlocks.Length != 0)
        {
            ShowRomBlocks();
        }
    }

    /// <summary>
    /// The pins of a port that nothing else drives and that are high: as outputs, or as
    /// inputs, which a clear attribute bit pulls to the latch's level.
    /// </summary>
    private int HeldHigh(int port)
        => _memory[PortData(port) + 1] & (_memory[PortData(port) + 2] | ~_memory[PortData(port) + 3]);

    private void ShowRomBlocks()
    {
        Array.Fill(_romBlocks, -1);
        UpdateRomBlocks();
    }

    /// <summary>Shows the blocks the lines select. Firmware leaves some to the pull-up of an input.</summary>
    private void UpdateRomBlocks()
    {
        if (_romBlocks.Length == 0)
        {
            return;
        }
        int addressed = _memory[AddressControl] >> FirstAddressEnable & AddressPinMask;
        int held = HeldHigh(AddressPinPort) >> FirstAddressPin & AddressPinMask & ~addressed;
        int blocks = _image.Length / (2 * RomBlockWords);
        bool changed = false;
        for (int i = 0; i < _romBlocks.Length; i++)
        {
            int block = ((i & addressed) | held) % blocks;
            if (_romBlocks[i] != block)
            {
                if (!changed)
                {
                    KeepCachedLine();
                }
                _romBlocks[i] = block;
                RomWords(block * RomBlockWords, RomBlockWords).CopyTo(_memory.AsSpan((int)ExternalStart + i * RomBlockWords));
                changed = true;
            }
        }
        if (changed)
        {
            RomWords(_romBlocks[0] * RomBlockWords + RomMirrorStart, RomMirrorEnd - RomMirrorStart)
                .CopyTo(_memory.AsSpan(RomMirrorStart));
            ShowCachedLine();
            _loops.Cancel();
            Cpu.InvalidateDecodedBlocks();
        }
    }
}
