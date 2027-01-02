// SPDX-License-Identifier: GPL-2.0-or-later
// Independently written replacement of an internal ROM. No vendor ROM words are included.
using System.Buffers.Binary;
using GeneralPlus.Core.Storage;

namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// What the internal ROM does on boards without program memory outside the chip. It loads a
/// short program from the serial flash, and that one keeps calling the ROM: to read the
/// flash, to count down its timers and to play sounds. The calls arrive here instead.
/// </summary>
/// <remarks>
/// Programs and the ROM share the low RAM; the addresses here are those the programs use.
/// The addresses of the entry points are fixed as well.
/// </remarks>
internal sealed partial class InternalServices
{
    // Entry points programs call.
    private const uint ReadFlashEntry = 0xf000;
    private const uint StartSongEntry = 0xf56f;
    private const uint ResetControllersEntry = 0xf58f;
    private const uint StopChannelEntry = 0xf7a0;
    private const uint PlayVoiceEntry = 0xf931;
    private const uint OpenVoiceEntry = 0xfa1d;
    private const uint LoadSongEntry = 0xfb26;
    private const uint LoadVoiceEntry = 0xfb4f;
    private const uint DecodeVoiceEntry = 0xfbbf;
    // Interrupt handlers, which only the vectors know.
    private const uint FastInterrupt = 0xf100;
    private const uint TimerInterrupt = 0xf110;
    private const uint OtherInterrupt = 0xf120;

    private const uint BreakVector = 0xfff5;
    private const uint FastInterruptVector = 0xfff6;
    private const uint ResetVector = 0xfff7;
    private const uint TimerVector = 0xfffc;
    public const uint LastVector = 0xffff;
    // The program goes on only when the bytes of the ROM add up to this, modulo 10000h.
    private const ushort ExpectedSum = 0x6479;
    private const uint Filler = 0xf800;
    private const uint FillerEnd = 0xf900;
    public const uint RomStart = 0xf000;
    private const ushort ReturnInstruction = 0x9a90;
    private const ushort InterruptReturnInstruction = 0x9a98;

    private const uint FlashData = 0x0004;
    private const uint LongTimers = 0x0008;
    private const int LongTimerCount = 10;
    private const uint ShortTimers = 0x0013;
    private const int ShortTimerCount = 3;
    private const uint InterruptFlags = 0x0012;
    private const uint FlashAddress = 0x001d;
    private const uint SecondFlashStart = 0x0031;

    private const uint TimerControl = 0x78d8;
    private const uint TimerStatus = 0x78a1;
    private const ushort TopBit = 0x8000;

    // Where programs see the flash, in words.
    private const uint FlashStart = 0x20000;
    private const uint LoaderStart = 0x2e00;
    private const int LargestLoader = 0x0200;
    private const ushort InitialStack = 0x2fff;

    private readonly Gpl162xx _machine;
    private readonly ReadOnlyMemory<byte> _flash;

    public InternalServices(Gpl162xx machine, ReadOnlyMemory<byte> flash)
    {
        _machine = machine;
        _flash = flash;
        for (int voice = 0; voice < _voices.Length; voice++)
        {
            _voices[voice] = new AdpcmWave(flash);
        }
    }

    /// <summary>
    /// What the flash holds from its byte 24h: the ROM takes no other for a program. It can also
    /// read flashes whose words are XORed with a key made from the header, which are not supported.
    /// </summary>
    private static ReadOnlySpan<byte> Signature => [0x34, 0x12, 0x78, 0x56, 0xbc, 0x9a, 0xf0, 0xde, 0xed, 0x0f, 0xa9, 0xcb, 0x65, 0x87, 0x21, 0x43];

    /// <summary>Registers the ROM leaves set for the program.</summary>
    private static readonly (ushort Address, ushort Value)[] InitialRegisters =
    [
        (0x782d, 0x0005), (0x7870, 0x0ff2), (0x7872, 0x1003), (0x7873, 0x1003), (0x7819, 0x0002), (0x7817, 0x0020),
        (0x7807, 0x8418), (0x7803, 0x0003), (0x786a, 0x0168), (0x786b, 0x0168), (0x7868, 0xffff), (0x7840, 0xffff),
        (0x7820, 0xff8f), (0x7940, 0x8003), (0x7945, 0x0100)
    ];

    /// <summary>Whether a serial flash holds a program for this ROM.</summary>
    public static bool CanStartFrom(ReadOnlySpan<byte> flash) => flash.Length > 0x24 + Signature.Length && flash[0x24..].StartsWith(Signature);

    /// <summary>Resets the sound and puts the program in RAM as the ROM does after power-up.</summary>
    /// <param name="source">Where <see cref="FindProgram"/> found it.</param>
    /// <param name="words">Its length.</param>
    /// <returns>Where it starts.</returns>
    public uint Start(uint source, int words)
    {
        ResetSound();
        PlaceEntries();
        foreach ((ushort address, ushort value) in InitialRegisters)
        {
            _machine.Write(address, value);
        }
        // Flash addresses from here on are in a second chip, on boards that have one.
        _machine.Write(SecondFlashStart, ushort.MaxValue);
        for (uint word = 0; word < words; word++)
        {
            _machine.Write(LoaderStart + word, ReadFlashWord(source + word));
        }
        _machine.Cpu.State.Registers[0] = InitialStack;
        return LoaderStart;
    }

    /// <summary>The word of the flash the program to load starts at, and its length.</summary>
    /// <exception cref="InvalidDataException">The header names no program in the flash.</exception>
    public (uint Source, int Words) FindProgram()
    {
        ReadOnlySpan<byte> image = _flash.Span;
        uint start = BinaryPrimitives.ReadUInt32LittleEndian(image);
        int words = (ushort)(BinaryPrimitives.ReadUInt16LittleEndian(image[4..]) - (ushort)start);
        if (!CanStartFrom(image) || start < FlashStart || words is 0 or > LargestLoader || (start - FlashStart + (long)words) * 2 > image.Length)
        {
            throw new InvalidDataException("The boot header names no program in the flash.");
        }
        return (start - FlashStart, words);
    }

    /// <summary>Does the work of a routine that the CPU is about to return from.</summary>
    /// <returns>Whether there was any.</returns>
    public bool Call(uint address)
    {
        switch (address)
        {
            case ReadFlashEntry:
                ReadFlash();
                break;
            case TimerInterrupt:
                CountTimers();
                break;
            case FastInterrupt:
                PlayVoices();
                PlaySong();
                break;
            case StartSongEntry:
                StartSong();
                break;
            case ResetControllersEntry:
                ResetControllers();
                break;
            // The entry itself saves the registers.
            case StopChannelEntry + 1:
                WorkFor(StopChannel((int)_machine.Cpu.State.Registers[1]));
                break;
            case OpenVoiceEntry:
                OpenVoice();
                WorkFor(OpenVoiceCycles);
                break;
            case PlayVoiceEntry:
                WorkFor(PlayVoiceCycles + PlayVoice());
                break;
            // The ROM fills buffers ahead here; songs and voices are read as they play.
            case LoadSongEntry or LoadVoiceEntry:
                WorkFor(LoadPageCycles + TransferCycles(ReadPageBytes));
                return false;
            case DecodeVoiceEntry:
                return DecodeVoice();
            case WorkLoop or RestoringWorkLoop:
                return PassWorkLoop();
            case StopChannelEntry or OtherInterrupt or (> WorkLoop and < WorkLoop + WorkLoopWords)
                or (> RestoringWorkLoop and < RestoringWorkLoop + RestoringWorkLoopWords):
                return false;
            default:
                throw new NotSupportedException($"The program calls the internal ROM at {address:x4}, which is unknown.");
        }
        return true;
    }

    public void Archive(SessionArchive archive)
    {
        ArchiveVoices(archive);
        ArchiveSong(archive);
    }

    private void PlaceEntries()
    {
        foreach (uint entry in (ReadOnlySpan<uint>)[ReadFlashEntry, StartSongEntry, ResetControllersEntry])
        {
            _machine.PlaceInternalRom(entry, ReturnInstruction);
        }
        foreach (uint entry in (ReadOnlySpan<uint>)[PlayVoiceEntry, OpenVoiceEntry, LoadSongEntry, LoadVoiceEntry, DecodeVoiceEntry])
        {
            _machine.PlaceInternalRom(entry, Goto);
            _machine.PlaceInternalRom(entry + 1, (ushort)WorkLoop);
        }
        _machine.PlaceInternalRom(StopChannelEntry, SaveRegisters);
        _machine.PlaceInternalRom(StopChannelEntry + 1, Goto);
        _machine.PlaceInternalRom(StopChannelEntry + 2, (ushort)RestoringWorkLoop);
        PlaceWorkLoops();
        foreach (uint handler in (ReadOnlySpan<uint>)[FastInterrupt, TimerInterrupt, OtherInterrupt])
        {
            _machine.PlaceInternalRom(handler, InterruptReturnInstruction);
        }
        for (uint vector = BreakVector; vector <= LastVector; vector++)
        {
            uint handler = vector switch
            {
                FastInterruptVector => FastInterrupt,
                TimerVector => TimerInterrupt,
                ResetVector => LoaderStart,
                _ => OtherInterrupt
            };
            _machine.PlaceInternalRom(vector, (ushort)handler);
        }
        PlaceColors();
        PlaceFiller();
    }

    /// <summary>Fills an unused part with what the expected sum still lacks.</summary>
    private void PlaceFiller()
    {
        ushort missing = ExpectedSum;
        for (uint address = RomStart; address <= LastVector; address++)
        {
            ushort word = _machine.Peek(address);
            missing -= (ushort)((word >> 8) + (word & 0xff));
        }
        for (uint address = Filler; address < FillerEnd; address++)
        {
            int high = Math.Min((int)missing, byte.MaxValue);
            int low = Math.Min(missing - high, byte.MaxValue);
            _machine.PlaceInternalRom(address, (ushort)((high << 8) | low));
            missing -= (ushort)(high + low);
        }
    }

    private ushort ReadFlashWord(uint word)
    {
        long address = 2L * word;
        return address < _flash.Length - 1 ? BinaryPrimitives.ReadUInt16LittleEndian(_flash.Span[(int)address..]) : ushort.MaxValue;
    }

    /// <summary>A 32-bit number the program keeps in two words.</summary>
    private uint ReadLong(uint address) => _machine.Peek(address) | ((uint)_machine.Peek(address + 1) << 16);

    /// <summary>Copies four words of the flash to RAM.</summary>
    private void ReadFlash()
    {
        uint source = ReadLong(FlashAddress) - FlashStart;
        for (uint word = 0; word < 4; word++)
        {
            _machine.Write(FlashData + word, ReadFlashWord(source + word));
        }
        Charge(ReadFlashCycles + TransferCycles(ReadFlashBytes));
    }

    /// <summary>Counts the program's timers down to zero.</summary>
    private void CountTimers()
    {
        Charge(TimerInterruptCycles);
        if ((_machine.Read(TimerStatus) & TopBit) == 0)
        {
            return;
        }
        _machine.Write(TimerControl, (ushort)(_machine.Read(TimerControl) | TopBit));
        _machine.Write(InterruptFlags, (ushort)(_machine.Peek(InterruptFlags) | TopBit));
        CountDown(ShortTimers, ShortTimerCount);
        CountDown(LongTimers, LongTimerCount);
    }

    private void CountDown(uint first, int count)
    {
        for (uint timer = first; timer < first + count; timer++)
        {
            ushort value = _machine.Peek(timer);
            if (value != 0)
            {
                _machine.Write(timer, (ushort)(value - 1));
            }
        }
    }
}
