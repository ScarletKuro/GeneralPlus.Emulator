// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>Experimental GPL16238B NAND boot and word bus, for interpreter bring-up.</summary>
public sealed partial class Gpl16238B : CpuBus
{
    // The loader fits in 12K words. Later code uses stack and vector storage up to 0x6fff.
    private const int BootRamWords = 0x3000;
    private const uint ExternalStart = 0x20000;
    private static readonly UnspMemoryLayout Layout = new(0x7000, 0xf000, 0x10000, ExternalStart, 0x200000, 0xfff7);
    private readonly ushort[] _memory = new ushort[UnspCpu.ProgramCounterMask + 1];
    private readonly SmallPageNand _nand;

    /// <summary>Simulates the internal loader from a raw NAND image including spare bytes.</summary>
    public Gpl16238B(ReadOnlyMemory<byte> image)
    {
        _nand = new SmallPageNand(image);
        // External code shares writable memory with DMA. Never cache instruction blocks.
        Cpu = new UnspCpu(this, Layout) { DirectRamWrites = false };
        _renderer = new VideoRenderer(address => _memory[address & UnspCpu.ProgramCounterMask]);
        Reset();
    }

    /// <inheritdoc/>
    public void Reset()
    {
        Array.Clear(_memory);
        Array.Clear(_palette);
        Array.Clear(_sprites);
        Array.Fill(Pixels, 0xff000000u);
        _renderer.Reset();
        _nand.Command(0xff);
        _lastTimerCycle = 0;
        _timerBPhase = 0;
        VerticalBlanks = 0;
        DmaTransfers = 0;
        NandReads = 0;
        LastRegisterRead = 0;
        Cpu.PendingCycles = 0;
        Cpu.InstructionCount = 0;
        Cpu.RomInstructionCount = 0;
        PortD?.Invoke(0, 0);

        ReadOnlySpan<byte> header = _nand.Data(0);
        // Word-swapped GPnandnand signature on the 8-bit bus.
        if (!header.StartsWith(SmallPageNand.Signature))
        {
            throw new InvalidDataException("Missing GPnandnand boot header.");
        }
        uint destination = BinaryPrimitives.ReadUInt32LittleEndian(header[0x14..]);
        int pages = BinaryPrimitives.ReadUInt16LittleEndian(header[0x18..]);
        const int words = SmallPageNand.DataSize / 2;
        if (pages == 0 || pages > _nand.PageCount || destination >= BootRamWords || destination + pages * words > BootRamWords)
        {
            throw new InvalidDataException("NAND boot block exceeds the image or internal loader RAM.");
        }
        for (int page = 0; page < pages; page++)
        {
            ReadOnlySpan<byte> data = _nand.Data(page);
            for (int i = 0; i < words; i++)
            {
                _memory[destination + page * words + i] = BinaryPrimitives.ReadUInt16LittleEndian(data[(2 * i)..]);
            }
        }
        Array.Copy(_memory, (int)destination + 5, _memory, 0x7820, 5);
        // Code is copied into writable memory. Leave all direct ROM mappings disabled.
        // Internal ROM dispatches each interrupt through a two-word jump in high RAM.
        _memory[0xfff6] = 0x6fec;
        for (int line = 0; line < 8; line++)
        {
            _memory[0xfff8 + line] = (ushort)(0x6ff0 + line * 2);
        }
        Cpu.Reset();
        ScheduleNextEdge();
        Cpu.SetProgramCounter(destination + 0x20);
    }

    /// <summary>The shared µ'nSP 2.0 interpreter, positioned after the simulated loader.</summary>
    public UnspCpu Cpu { get; }

    /// <summary>Board callback receiving port D latch and direction on changes and returning pin levels.</summary>
    public Func<ushort, ushort, ushort>? PortD { get; set; }

    /// <summary>Number of bytes read through the NAND data register.</summary>
    public long NandReads { get; private set; }

    /// <summary>Most recent register read by CPU or DMA.</summary>
    public uint LastRegisterRead { get; private set; }

    /// <inheritdoc/>
    public override ushort Read(uint address)
    {
        if (address is < 0x7000 or >= 0x8000)
        {
            return _memory[address];
        }
        LastRegisterRead = address;
        ushort value = _memory[address];
        switch (address)
        {
            case >= 0x7300 and < 0x7400:
                return _palette[PaletteIndex(address)];
            case >= 0x7400 and < 0x7800:
                return _sprites[SpriteIndex(address)];
            case 0x707c:
                return 0x8000; // Frame buffer engine idle.
            case 0x780f:
                return 2;
            case 0x7819:
                return (ushort)(value & ~2); // Cache flush completes synchronously.
            case 0x7850:
                return (ushort)(value | 0x8000);
            case 0x7854:
                NandReads++;
                return _nand.Read();
            case 0x7860 or 0x7868 or 0x7870:
                int port = (int)(address - 0x7860) / 8;
                ushort direction = _memory[address + 2];
                return (ushort)((value & direction) | (Buttons[port] & ~direction));
            case 0x7af0:
                return BinaryPrimitives.ReverseEndianness(value);
            default:
                return value;
        }
    }

    /// <inheritdoc/>
    public override void Write(uint address, ushort value)
    {
        if (address is 0x7abf or 0x7063)
        {
            _memory[address] &= (ushort)~value;
            if (address == 0x7063)
            {
                UpdateVideoInterrupt();
            }
            return;
        }
        if (address == 0x78ca)
        {
            AdvanceTimer();
            _memory[address] = value;
            _timerBPhase = 0;
            ScheduleNextEdge();
            return;
        }
        if (address == 0x78c8)
        {
            AdvanceTimer();
            ushort old = _memory[address];
            if (((old ^ value) & 0x2000) != 0)
            {
                _timerBPhase = 0;
            }
            _memory[address] = (ushort)((old & ~value & 0x8000) | (value & 0x7fff));
            UpdateTimerInterrupt();
            ScheduleNextEdge();
            return;
        }
        _memory[address] = value;
        switch (address)
        {
            case >= 0x7300 and < 0x7400:
                _palette[PaletteIndex(address)] = value;
                break;
            case >= 0x7400 and < 0x7800:
                _sprites[SpriteIndex(address)] = value;
                break;
            case 0x7072:
                CopySprites(value);
                break;
            case 0x7062:
                UpdateVideoInterrupt();
                break;
            case 0x7851:
                _nand.Command((byte)value);
                break;
            case 0x7853:
                _nand.Address((uint)value << 16 | _memory[0x7852]);
                break;
            case 0x7878 or 0x7879 or 0x787a:
                if (address == 0x7878)
                {
                    _memory[0x7879] = value;
                }
                ushort latch = _memory[0x7879];
                ushort direction = _memory[0x787a];
                _memory[0x7878] = PortD?.Invoke(latch, direction) ?? (ushort)(latch & direction);
                break;
            case >= 0x7a80 and < 0x7aa0 when (address & 7) == 0 && (value & 1) != 0:
                Transfer(address, value);
                break;
        }
    }
}
