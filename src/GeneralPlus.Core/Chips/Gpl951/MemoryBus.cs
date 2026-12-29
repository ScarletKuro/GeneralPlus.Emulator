// SPDX-License-Identifier: GPL-2.0-or-later
// Managed adaptation of src/machine.cpp.
// GPL951xx reference copyright David Haywood; video reference copyright Ryan Holtz.
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.Cpu.Compilation;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Dma;

namespace GeneralPlus.Core.Chips.Gpl951;

/// <summary>Word-addressed RAM, hardware registers, boot ROM, banked video windows, XIP and SPI registers.</summary>
public sealed partial class MemoryBus : CpuBus
{
    /// <summary>The CPU's 22-bit word address space; addresses wrap within it.</summary>
    public const uint AddressMask = 0x3fffff;

    /// <summary>Size in bytes of the vendor boot ROM mapped at word address 0x8000.</summary>
    public const int BootRomSize = 8192;
    private ushort _paletteBank;
    private ushort _spriteBank;

    /// <summary>
    /// Words 0x0000-0x8fff: internal RAM, the stored value of each hardware
    /// register at 0x7000-0x7fff and the boot ROM at 0x8000-0x8fff.
    /// </summary>
    public ushort[] Memory { get; } = new ushort[0x9000];

    /// <summary>Palette RAM behind the banked 0x7300-0x73ff window, selected by register 0x703a.</summary>
    public ushort[] Palette { get; } = new ushort[4096];

    /// <summary>Sprite attribute RAM behind the banked 0x7400-0x77ff window, selected by register 0x707e.</summary>
    public ushort[] Sprites { get; } = new ushort[4096];

    /// <summary>The serial flash chip, read directly through the XIP window from word address 0x9000.</summary>
    public SpiFlash Flash { get; }

    /// <summary>The SPI controller at 0x7b40-0x7b48 that issues commands to <see cref="Flash"/>.</summary>
    public SpiController Spi { get; }

    /// <summary>
    /// Hardware registers. The bus declares the video bank, sprite copy, XIP
    /// bank and SPI controller registers it implements; the SoC declares the rest.
    /// </summary>
    public RegisterMap Registers { get; } = new();

    /// <summary>Machine timing for register accesses; null when the bus is used without a machine.</summary>
    internal IRegisterClock? Clock { get; set; }

    /// <summary>Optional observer of writes and register reads; null in normal operation.</summary>
    internal IBusAccessObserver? AccessObserver { get; set; }

    /// <summary>Build the bus with a boot ROM and SPI flash image, declare its registers and reset it.</summary>
    /// <param name="bootRom">Exactly <see cref="BootRomSize"/> little-endian bytes, or empty for no boot ROM.</param>
    /// <param name="flashImage">The SPI flash contents, or empty for absent flash that reads as 0xffff.</param>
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
            Memory[0x8000 + i] = (ushort)(bootRom[i * 2] | (bootRom[(i * 2) + 1] << 8));
        }

        DeclareRegisters();
        Reset();
    }

    /// <summary>
    /// Clear RAM, register storage and the palette and sprite banks, and reset
    /// the SPI controller; the boot ROM and flash contents are kept.
    /// </summary>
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

    /// <summary>
    /// Read a word as the CPU sees it: RAM and boot ROM, the banked palette and
    /// sprite windows, hardware registers, or flash through the banked XIP window.
    /// </summary>
    /// <param name="address">Word address; bits above <see cref="AddressMask"/> are ignored.</param>
    /// <exception cref="NotSupportedException">The address is an undeclared hardware register.</exception>
    public override ushort Read(uint address)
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
        if (address < 0x7000)
        {
            AccessObserver?.ObserveRamRead(address);
            return Memory[address];
        }
        if (address >= 0x8000)
        {
            return Memory[address];
        }
        if (address >= 0x7300 && address < 0x7400)
        {
            return Palette[((_paletteBank * 256) + address - 0x7300) % (uint)Palette.Length];
        }
        if (address >= 0x7400 && address < 0x7800)
        {
            return Sprites[((_spriteBank * 1024) + address - 0x7400) % (uint)Sprites.Length];
        }
        return ReadRegister(address);
    }

    /// <summary>
    /// Write a word as the CPU does: RAM, the banked palette and sprite windows
    /// or a hardware register; writes to the boot ROM and flash are ignored.
    /// </summary>
    /// <param name="address">Word address; bits above <see cref="AddressMask"/> are ignored.</param>
    /// <param name="value">Word to store.</param>
    /// <exception cref="NotSupportedException">The address is an undeclared hardware register.</exception>
    public override void Write(uint address, ushort value)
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
            Palette[((_paletteBank * 256) + address - 0x7300) % (uint)Palette.Length] = value;
            return;
        }
        if (address >= 0x7400 && address < 0x7800)
        {
            Memory[address] = value;
            Sprites[((_spriteBank * 1024) + address - 0x7400) % (uint)Sprites.Length] = value;
            return;
        }
        WriteRegister(address, value);
    }

    private ushort ReadRegister(uint address)
    {
        AccessObserver?.ObserveRegisterRead(address);
        ref readonly RegisterMap.Entry register = ref Registers[address];
        if (!register.Declared)
        {
            throw new NotSupportedException($"Peripheral read at word address {address:x4} has not been ported.");
        }
        if ((register.Timing & RegisterTiming.ReadsCurrentTime) != 0)
        {
            Clock?.UpdateTime();
        }
        ushort value = register.Reader is { } reader ? reader(address) : Memory[address];
        RegisterAccessed?.Invoke(address, value, false);
        return value;
    }

    private void WriteRegister(uint address, ushort value)
    {
        ref readonly RegisterMap.Entry register = ref Registers[address];
        if (!register.Declared)
        {
            throw new NotSupportedException($"Peripheral write at word address {address:x4} has not been ported.");
        }
        RegisterTiming timing = register.Timing;
        if ((timing & RegisterTiming.WriteCompletesElapsedTime) != 0)
        {
            Clock?.CompleteElapsedTime();
        }
        ushort old = Memory[address];
        Memory[address] = value;
        if (register.Writer is { } writer)
        {
            writer(address, old, value);
        }
        else if (register.QueuedWriter is { } queued)
        {
            // Outside compiled code the effect runs at once, capturing the register as it is now.
            QueuedWrite write = new((ushort)address, old, value, Memory[register.QueuedCapture]);
            queued(new ReadOnlySpan<QueuedWrite>(in write));
        }
        if ((timing & RegisterTiming.WriteMovesEdges) != 0)
        {
            Clock?.ReevaluateEdges();
        }
        RegisterAccessed?.Invoke(address, value, true);
    }

    /// <summary>Registers implemented by the bus itself.</summary>
    private void DeclareRegisters()
    {
        // Video bank selects and the sprite copy engine. Their writes take
        // effect at once; elapsed time is completed first like other
        // registers that are not streamed.
        Registers.Declare(0x703a, 0x703a, RegisterTiming.WriteCompletesElapsedTime);
        Registers.MapWrite(0x703a, (_, _, value) => _paletteBank = (ushort)((value & 12) >> 2));
        Registers.Declare(0x707e, 0x707e, RegisterTiming.WriteCompletesElapsedTime);
        Registers.MapWrite(0x707e, (_, _, value) => _spriteBank = (ushort)(value & 3));
        Registers.Declare(0x7070, 0x7072, RegisterTiming.WriteCompletesElapsedTime);
        Registers.MapRead(0x7072, static _ => 0);
        Registers.MapWrite(0x7072, (_, _, value) => CopySprites(value));
        // XIP bank above 0x200000; reads of the window apply it, so writes
        // depend on no elapsed time.
        Registers.Declare(0x7810, 0x7810, RegisterTiming.None);
        // SPI controller: control reads reflect transfer progress; writes
        // stream data without depending on machine time.
        Registers.Declare(0x7b40, 0x7b48, RegisterTiming.ReadsCurrentTime);
        Registers.MapRead(0x7b40, _ => Spi.ReadControl());
        Registers.MapWrite(0x7b40, 0x7b48, (address, _, value) => Spi.WriteRegister(address, value));
    }

    private void CopySprites(ushort count)
    {
        uint destination = (uint)(Memory[0x7071] & 0x3ff);
        uint length = (uint)(count & 0x3ff) + 1;
        for (uint i = 0; i < length; i++)
        {
            if (destination + i < 0x400)
            {
                uint source = Memory[0x7070] + i;
                ushort value = Read(source);
                Write(0x7400 + destination + i, value);
                SpriteCopied?.Invoke(new DmaAccess(DmaAccess.SpriteCopy, source, value, Write: false, 0x7400 + destination + i));
                SpriteCopied?.Invoke(new DmaAccess(DmaAccess.SpriteCopy, 0x7400 + destination + i, value, Write: true, source));
            }
        }

        Memory[0x7072] = 0;
    }
}
