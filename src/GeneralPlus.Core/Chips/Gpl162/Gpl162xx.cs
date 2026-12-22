// SPDX-License-Identifier: GPL-2.0-or-later
// Chip layout and NAND boot derived from MAME generalplus_gpl162xx_b_soc.cpp and
// generalplus_gpl16250_nand.cpp, BSD-3-Clause, copyright David Haywood.
using System.Buffers.Binary;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>Experimental GPL162xx: NAND boot, word bus and the peripherals firmware needs to start.</summary>
/// <remarks>
/// Models a family member with 28K words of internal RAM. Which one the tested
/// device has is not established: see docs/gpl162xx/REFERENCE_AUDIT.md.
/// </remarks>
public sealed partial class Gpl162xx : CpuBus
{
    // The loader fits in 12K words. Later code uses stack and vector storage up to 0x6fff.
    private const int BootRamWords = 0x3000;
    private const uint ExternalStart = 0x20000;
    private static readonly UnspMemoryLayout Layout = new(0x7000, 0xf000, 0x10000, ExternalStart, 0x200000, 0xfff7);
    private readonly ushort[] _memory = new ushort[UnspCpu.ProgramCounterMask + 1];
    private readonly SmallPageNand _nand;
    private readonly DmaController _dma;
    private readonly List<string> _unmodelled = [];

    /// <summary>Simulates the internal loader from a raw NAND image including spare bytes.</summary>
    public Gpl162xx(ReadOnlyMemory<byte> image)
    {
        _nand = new SmallPageNand(image);
        _romIdentity = PersistenceHash.Compute(_nand.Image);
        Cpu = new UnspCpu(this, Layout);
        Cpu.MapWritableCode(_memory);
        _loops = new ChipLoopFastForward(this);
        _renderer = new VideoRenderer(_memory);
        _sound = new SpgSoundProcessor(_memory);
        _dma = new DmaController(_memory, channels: 4,
            address => Read(address & UnspCpu.ProgramCounterMask),
            (address, value) => Write(address & UnspCpu.ProgramCounterMask, value))
        {
            Completed = OnDmaCompleted,
            PacedDestination = IsDacData
        };
        DeclareRegisters();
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
        _dma.Reset();
        _dmaInterrupts = 0;
        ResetSound();
        _random = RandomSeed;
        _unmodelled.Clear();
        Array.Clear(_timerPhases);
        Array.Clear(_timebasePhases);
        _timerTime = 0;
        VerticalBlanks = 0;
        DmaTransfers = 0;
        NandReads = 0;
        _steppedFrame = false;
        _loops.Reset();
        Cpu.PendingCycles = 0;
        Cpu.InstructionCount = 0;
        Cpu.RomInstructionCount = 0;
        UpdateEeprom();
        ResetExternalInterrupt();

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
        // Internal ROM dispatches each interrupt through a two-word jump in high RAM.
        _memory[0xfff6] = 0x6fec;
        for (int line = 0; line < 8; line++)
        {
            _memory[0xfff8 + line] = (ushort)(0x6ff0 + line * 2);
        }
        Cpu.InvalidateDecodedBlocks();
        Cpu.Reset();
        ReevaluateEdges();
        Cpu.SetProgramCounter(destination + 0x20);
    }

    /// <summary>The shared µ'nSP 2.0 interpreter, positioned after the simulated loader.</summary>
    public UnspCpu Cpu { get; }

    /// <summary>Number of bytes read through the NAND data register.</summary>
    public long NandReads { get; private set; }

    /// <summary>Completed DMA transfers across all four channels.</summary>
    public long DmaTransfers { get; private set; }

    /// <summary>
    /// Hardware features firmware switched on that the model does not implement,
    /// in the order first used; cleared by a reset or restore.
    /// </summary>
    public IReadOnlyList<string> UnmodelledFeatures => _unmodelled;

    /// <inheritdoc/>
    public override ushort Read(uint address)
    {
        if (_accessObserver is not null)
        {
            ObserveRead(_accessObserver, address);
        }
        return address switch
        {
            < RegisterMap.First or > RegisterMap.Last => _memory[address],
            >= 0x7300 and < 0x7400 => _palette[PaletteIndex(address)],
            >= 0x7400 and < 0x7800 => _sprites[SpriteIndex(address)],
            _ => ReadRegister(address)
        };
    }

    /// <inheritdoc/>
    public override void Write(uint address, ushort value)
    {
        _accessObserver?.ObserveWrite(address, _memory[address], value);
        switch (address)
        {
            case < RegisterMap.First or > RegisterMap.Last:
                if (_memory[address] != value)
                {
                    _memory[address] = value;
                    Cpu.OnCodeMemoryChanged(address);
                }
                break;
            case >= 0x7300 and < 0x7400:
                _palette[PaletteIndex(address)] = value;
                break;
            case >= 0x7400 and < 0x7800:
                _sprites[SpriteIndex(address)] = value;
                break;
            default:
                WriteRegister(address, value);
                break;
        }
    }

    private static void ObserveRead(IBusAccessObserver observer, uint address)
    {
        if (address is < RegisterMap.First or > RegisterMap.Last)
        {
            observer.ObserveRamRead(address);
        }
        else
        {
            observer.ObserveRegisterRead(address);
        }
    }

    private void NoteUnmodelled(string feature)
    {
        if (!_unmodelled.Contains(feature))
        {
            _unmodelled.Add(feature);
        }
    }

    private void OnDmaCompleted(int channel, ushort mode)
    {
        DmaTransfers++;
        if ((mode & 0x100) != 0)
        {
            _dmaInterrupts |= 1 << channel;
        }
    }
}
