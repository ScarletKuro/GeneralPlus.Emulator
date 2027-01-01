// SPDX-License-Identifier: GPL-2.0-or-later
// Chip layout and NAND boot derived from MAME generalplus_gpl162xx_b_soc.cpp and
// generalplus_gpl16250_nand.cpp, BSD-3-Clause, copyright David Haywood.
using System.Buffers.Binary;
using System.Numerics;
using GeneralPlus.Core.Cpu;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals;
using GeneralPlus.Core.Peripherals.Dma;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>Experimental GPL162xx: NAND, serial flash and ROM boot, word bus and the peripherals firmware needs to start.</summary>
/// <remarks>
/// Models a family member with 28K words of internal RAM. Which one a tested
/// device has is not established: see docs/gpl162xx/REFERENCE_AUDIT.md.
/// </remarks>
public sealed partial class Gpl162xx : CpuBus
{
    private static readonly UnspMemoryLayout Layout = new(0x7000, RomMirrorStart, RomMirrorEnd, ExternalStart, BankWindowStart - ExternalStart, 0xfff7);
    private readonly ushort[] _memory;
    private readonly SmallPageNand? _nand;
    private ReadOnlyMemory<byte> _image;
    private readonly DmaController _dma;
    private readonly List<string> _unmodelled = [];

    /// <summary>Starts the chip from a raw NAND image including spare bytes, serial flash, or from a ROM on the external bus.</summary>
    /// <param name="image">The cartridge's contents.</param>
    /// <param name="format">What it boots from.</param>
    /// <param name="externalRamSize">Bytes of RAM next to a ROM of up to 32 MiB, or 0 without any.</param>
    public Gpl162xx(ReadOnlyMemory<byte> image, CartridgeFormat format = CartridgeFormat.Nand, int externalRamSize = 0)
    {
        _image = image;
        Pixels = _screen;
        _externalRamWords = ExternalRamWords(externalRamSize, image.Length, format);
        bool large = format == CartridgeFormat.Rom && image.Length > SmallestRomBank;
        uint words = large ? LargeMemoryWords : MemoryWords;
        if (_externalRamWords != 0)
        {
            _romBankSize = Math.Max(SmallestRomBank, image.Length);
            _ramBehindRom = ExternalStart + ((uint)_romBankSize / 2);
            _externalRamStart = _ramBehindRom;
            _externalWords = _externalRamStart + _externalRamWords - ExternalStart;
            words = Math.Max(LargeMemoryWords, BitOperations.RoundUpToPowerOf2(ExternalStart + _externalWords));
        }
        _memory = new ushort[words];
        if (format == CartridgeFormat.Spi)
        {
            _flash = CreateFlash(image.Span);
            if (InternalServices.CanStartFrom(image.Span))
            {
                _services = new InternalServices(this, _flash.Data);
            }
        }
        _nand = format == CartridgeFormat.Nand ? new SmallPageNand(image) : null;
        _readOnlyExternal = _nand is null && _flash is null;
        _romIdentity = PersistenceHash.Compute(image.Span);
        Cpu = new UnspCpu(this, Layout);
        Cpu.TrapEmptyBootRegion = _services is not null;
        Cpu.MapWritableCode(_memory, BankWindowStart, ExternalStart, _externalWords);
        _loops = new ChipLoopFastForward(this);
        _random = new RandomNumberGenerator(_memory);
        _horizontalBlank = new HorizontalBlank(_memory);
        _renderer = new VideoRenderer(_memory) { MemoryAddressMask = (uint)_memory.Length - 1 };
        _sound = new SpgSoundProcessor(_memory, hasUpperChannels: true);
        _dma = new DmaController(_memory, channels: 4, ReadForDma, WriteForDma)
        {
            Completed = OnDmaCompleted,
            CopyWhole = (mode, block) => TryCopyFromNand(mode, block) || TryCopySprites(mode, block),
            PacedDestination = IsDacData
        };
        DeclareRegisters();
        Reset();
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">Firmware left its flash without a loader to start from. The machine runs on as it was.</exception>
    public void Reset()
    {
        // Firmware can have rewritten the flash, so look before anything is cleared.
        (uint loader, int loaderWords) = _flash is null ? default : _services?.FindProgram() ?? FindSerialLoader(_flash);
        Array.Clear(_memory);
        Array.Clear(_palette);
        Array.Clear(_sprites);
        Array.Clear(_rotationTable);
        _renderer.Reset();
        FollowPanel();
        Array.Fill(Pixels, 0xff000000u);
        _nand?.Reset();
        _dma.Reset();
        ResetSound();
        _random.Reset();
        _unmodelled.Clear();
        Array.Clear(_timerPhases);
        Array.Clear(_timebasePhases);
        _timerTime = 0;
        VerticalBlanks = 0;
        _horizontalBlankTime = 0;
        _blankTime = 0;
        _horizontalBlank.DiscardPicture();
        DmaTransfers = 0;
        NandReads = 0;
        _steppedFrame = false;
        _loops.Reset();
        Cpu.PendingCycles = 0;
        Cpu.InstructionCount = 0;
        Cpu.RomInstructionCount = 0;
        UpdateEeprom();
        SyncInfraredLed();
        _blinkerStart = BlinkerStopped;
        _romBank = 0;
        _challenge?.Reset();
        _counter?.Reset();
        _lcd?.Reset();
        MotionSensor?.Reset();
        ResetSpi();
        ResetExternalInterrupt();
        _memory[BankSwitch] = DirectBank;
        _memory[ClockControl] = ClockEnabled;
        _memory[ManualConversionData] = BatterySample;

        uint? entry = null;
        if (_flash is not null && _services is null)
        {
            entry = LoadSerialFlash(_flash, loader, loaderWords);
        }
        else if (_nand is not null)
        {
            entry = LoadFromNand(_nand);
        }
        else if (_flash is null)
        {
            if (_externalRamWords != 0)
            {
                _externalRamStart = _ramBehindRom;
                SetExternalWords(_externalRamStart + _externalRamWords - ExternalStart);
            }
            LoadRom(_image.Span);
            ResetRomBlocks();
        }
        _internalRomDump?.CopyTo(_memory, InternalServices.RomStart);
        SelectCodeBank();
        Cpu.InvalidateDecodedBlocks();
        Cpu.Reset();
        if (_services is not null && _internalRomDump is null)
        {
            entry = _services.Start(loader, loaderWords);
        }
        ReevaluateEdges();
        if (entry is uint address)
        {
            Cpu.SetProgramCounter(address);
        }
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
            < RegisterMap.First => _memory[address],
            > RegisterMap.Last => UsesOtherBank(address) ? ReadBanked(address) : _memory[address],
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
                if (_lcd is not null && address >= ExternalStart)
                {
                    WriteLcd(_lcd, address, value);
                    // The same transfer again goes to the next pixel.
                    _loops.NoteHiddenEffect();
                }
                else if (UsesOtherBank(address))
                {
                    WriteBanked(address, value);
                }
                else
                {
                    StoreMemory(address, value);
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

    private void OnDmaCompleted(int channel, ushort mode) => DmaTransfers++;
}
