// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp.
// GPL951xx reference copyright David Haywood; video reference copyright Ryan Holtz.
namespace GeneralPlus.Core.Hardware;

/// <summary>Word-addressed RAM, boot ROM, banked video windows, XIP and SPI registers.</summary>
public sealed partial class MemoryBus
{
    public const uint AddressMask = 0x3fffff;
    public const int BootRomSize = 8192;
    private ushort _paletteBank;
    private ushort _spriteBank;

    public ushort[] Memory { get; } = new ushort[0x9000];
    public ushort[] Palette { get; } = new ushort[4096];
    public ushort[] Sprites { get; } = new ushort[4096];
    public SpiFlash Flash { get; }
    public SpiController Spi { get; }

    // Other hardware registers will be supplied by the SoC as it is ported.
    public Func<uint, ushort>? ReadPeripheral { get; set; }
    public Action<uint, ushort, ushort>? WritePeripheral { get; set; }

    /// <summary>
    /// Brings machine time up to date and processes any peripheral edge it
    /// reaches. Called before register reads other than palette and sprite
    /// RAM, so register contents reflect elapsed time.
    /// </summary>
    public Action? SynchronizeTime { get; set; }

    /// <summary>
    /// Brings machine time and all continuous peripheral state up to date.
    /// Called before register writes other than palette and sprite RAM, so
    /// state accumulated under the old register value is complete before the
    /// new value is stored.
    /// </summary>
    public Action? SynchronizePeripherals { get; set; }

    /// <summary>Optional observer of writes and register reads; null in normal operation.</summary>
    internal IBusAccessObserver? AccessObserver { get; set; }

    public MemoryBus(ReadOnlySpan<byte> bootRom = default, ReadOnlySpan<byte> flashImage = default)
    {
        if (!bootRom.IsEmpty && bootRom.Length != BootRomSize)
        {
            throw new ArgumentException("Boot ROMs must contain exactly 8192 bytes.", nameof(bootRom));
        }

        Flash = new SpiFlash(flashImage);
        Spi = new SpiController(Memory, Flash);
        for (int i = 0; i < bootRom.Length / 2; i++)
        {
            Memory[0x8000 + i] = (ushort)(bootRom[i * 2] | (bootRom[i * 2 + 1] << 8));
        }

        Reset();
    }

    public void Reset()
    {
        Array.Clear(Memory, 0, 0x8000);
        Array.Clear(Palette);
        Array.Clear(Sprites);
        _paletteBank = 0;
        _spriteBank = 0;
        Memory[0x707f] = 1;
        Spi.Reset();
    }

    public ushort Read(uint address)
    {
        address &= AddressMask;
        if (address >= 0x9000)
        {
            uint offset = address - 0x9000;
            if (address >= 0x200000)
            {
                uint bank = (uint)(Memory[0x7810] & 63);
                offset += (bank == 0 ? 0 : bank - 1) * 0x200000;
            }

            return Flash.ReadWord(unchecked(offset * 2));
        }
        if (address >= 0x8000 || address < 0x7000)
        {
            return Memory[address];
        }
        if (address >= 0x7300 && address < 0x7400)
        {
            return Palette[(_paletteBank * 256 + address - 0x7300) % (uint)Palette.Length];
        }
        if (address >= 0x7400 && address < 0x7800)
        {
            return Sprites[(_spriteBank * 1024 + address - 0x7400) % (uint)Sprites.Length];
        }
        AccessObserver?.ObserveRegisterRead(address);
        SynchronizeTime?.Invoke();
        if (address == 0x7b40)
        {
            return Spi.ReadControl();
        }
        if (address == 0x7072)
        {
            return 0;
        }
        if (IsStoredRegister(address))
        {
            return Memory[address];
        }
        if (ReadPeripheral is not null)
        {
            return ReadPeripheral(address);
        }

        throw new NotSupportedException($"Peripheral read at word address {address:x4} has not been ported.");
    }

    public void Write(uint address, ushort value)
    {
        address &= AddressMask;
        if (address >= 0x8000)
        {
            return;
        }
        AccessObserver?.ObserveWrite(address, Memory[address], value);
        if (address < 0x7000)
        {
            Memory[address] = value;
            return;
        }
        if (address >= 0x7300 && address < 0x7400)
        {
            Memory[address] = value;
            Palette[(_paletteBank * 256 + address - 0x7300) % (uint)Palette.Length] = value;
            return;
        }
        if (address >= 0x7400 && address < 0x7800)
        {
            Memory[address] = value;
            Sprites[(_spriteBank * 1024 + address - 0x7400) % (uint)Sprites.Length] = value;
            return;
        }

        if (!IsStoredRegister(address) && WritePeripheral is null)
        {
            throw new NotSupportedException($"Peripheral write at word address {address:x4} has not been ported.");
        }

        SynchronizePeripherals?.Invoke();
        ushort old = Memory[address];
        Memory[address] = value;
        switch (address)
        {
            case 0x703a:
                _paletteBank = (ushort)((value & 12) >> 2);
                return;

            case 0x707e:
                _spriteBank = (ushort)(value & 3);
                return;

            case 0x7072:
                CopySprites(value);
                return;
        }

        if (address >= 0x7b40 && address <= 0x7b48)
        {
            Spi.WriteRegister(address, value);
        }
        else if (!IsStoredRegister(address))
        {
            WritePeripheral!(address, old, value);
        }
    }

    private void CopySprites(ushort count)
    {
        uint destination = (uint)(Memory[0x7071] & 0x3ff);
        uint length = (uint)(count & 0x3ff) + 1;
        for (uint i = 0; i < length; i++)
        {
            if (destination + i < 0x400)
            {
                Write(0x7400 + destination + i, Read(Memory[0x7070] + i));
            }
        }

        Memory[0x7072] = 0;
    }

    private static bool IsStoredRegister(uint address)
    {
        return address is 0x703a or 0x7070 or 0x7071 or 0x7072 or 0x707e or 0x7810
            || (address >= 0x7b40 && address <= 0x7b48);
    }
}
