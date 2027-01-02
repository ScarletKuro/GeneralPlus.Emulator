// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl162;

/// <summary>A program from serial flash that calls the chip's internal ROM, which the image does not hold.</summary>
public sealed class InternalServicesTests
{
    private const int Loader = 0x100;
    private const int Voice = 0x400;
    private const int VoiceBlocks = 14;
    private const int Song = 0x800;
    private const int SilentSong = 0x900;
    private const uint Services = 0xf000;
    private const ushort Here = 0xee41; // jump to self
    private const ushort Call = 0xf040;
    private const uint FlashData = 0x0004;
    private const uint FlashAddress = 0x001d;
    private const uint SongState = 0x00ed;
    private const uint FinishedVoices = 0x01a0;
    private const uint DrumRequests = 0x08d2;
    private const uint BeatCount = 0x7b85;
    private const uint ReleasedChannels = 0x7b8a;
    private const uint PlayingChannels = 0x7b8f;

    private static byte[] Image(params ushort[] program)
    {
        var image = new byte[1 << 20];
        BinaryPrimitives.WriteUInt32LittleEndian(image, 0x20000 + Loader);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(4), (ushort)(Loader + program.Length));
        byte[] signature = [0x34, 0x12, 0x78, 0x56, 0xbc, 0x9a, 0xf0, 0xde, 0xed, 0x0f, 0xa9, 0xcb, 0x65, 0x87, 0x21, 0x43];
        signature.CopyTo(image, 0x24);
        Store(image, Loader, program);
        // Blocks of 16 bytes: two samples each from the header and 18 from nibbles.
        "RIFF\0\0\0\0WAVEfmt "u8.CopyTo(image.AsSpan(2 * Voice));
        Store(image, Voice + 8, [14, 0, 2, 1, 8000, 0, 0, 0, 16, 0x6164, 0x6174, 16 * VoiceBlocks, 0]);
        for (int block = 0; block < VoiceBlocks; block++)
        {
            Store(image, Voice + 21 + (8 * block), [0x1000, 0x0100, 0x0000, 0x0000]);
        }
        return image;
    }

    private static void Store(byte[] image, int word, ReadOnlySpan<ushort> words)
    {
        foreach (ushort value in words)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * word++), value);
        }
    }

    private static void Load(Gpl162xx chip, uint address, params ReadOnlySpan<ushort> words)
    {
        foreach (ushort word in words)
        {
            chip.Write(address++, word);
        }
    }

    private static Gpl162xx Chip(params ushort[] program) => new(Image(program), CartridgeFormat.Spi);

    private static void Run(Gpl162xx chip, int instructions)
    {
        for (int i = 0; i < instructions; i++)
        {
            chip.StepInstruction();
        }
    }

    [Fact]
    public void TheHeaderNamesTheProgramToStart()
    {
        byte[] image = Image(0x1234, Here);
        Assert.Equal(new CartridgeHeader(ChipFamily.Gpl162xx, CartridgeFormat.Spi), CartridgeFile.DetectHeader(image));
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);

        Assert.Equal(0x2e00u, chip.Cpu.ProgramCounter);
        Assert.Equal(0x1234, chip.Peek(0x2e00));
        Assert.Equal(0, chip.Peek(0x2e02));
        Assert.Equal(0x2fffu, chip.Cpu.State.Registers[0]);

        // Programs compare the sum of the ROM's bytes.
        int sum = 0;
        for (uint address = Services; address <= 0xffff; address++)
        {
            sum += (chip.Read(address) >> 8) + (chip.Read(address) & 0xff);
        }
        Assert.Equal(0x6479, sum & 0xffff);

        image[4] = 0;
        Assert.Throws<InvalidDataException>(() => new Gpl162xx(image, CartridgeFormat.Spi));
    }

    /// <summary>Programs add a picture's byte to the table's address and send the word to the LCD, low byte first.</summary>
    [Theory]
    [InlineData(0x00, 0x0000)]
    [InlineData(0x03, 0x001f)]
    [InlineData(0x1c, 0x07e0)]
    [InlineData(0xe0, 0xf800)]
    [InlineData(0x6d, 0x3988)]
    [InlineData(0xff, 0xffff)]
    public void TheRomHasTheLcdColorOfEveryByte(int color, int pixel)
    {
        ushort word = Chip(Here).Read(0xf1a9 + (uint)color);

        Assert.Equal(pixel, BinaryPrimitives.ReverseEndianness(word));
    }

    [Theory]
    [InlineData(0x20000, 0x0100)]
    [InlineData(0xa0000, 0xffff)] // past the end
    public void AReadCopiesFourWords(uint address, int expected)
    {
        Gpl162xx chip = Chip(Call, (ushort)Services, Here);
        Load(chip, FlashAddress, (ushort)address, (ushort)(address >> 16));

        Run(chip, 2);

        Assert.Equal(0x2e02u, chip.Cpu.ProgramCounter);
        Assert.Equal(expected, chip.Peek(FlashData));
        Assert.Equal(chip.Peek(FlashData + 3), expected == 0xffff ? 0xffff : 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheProgramCannotWriteTheRom(bool lcd)
    {
        // r1 = ee41; [f000] = r1; call f000; r2 = 1; [100] = r2; jmp self
        Gpl162xx chip = Chip(0x9309, Here, 0xd319, (ushort)Services, Call, (ushort)Services, 0x9441, 0xd512, 0x0100, Here);
        if (lcd)
        {
            chip.ConnectLcd();
            chip.Reset();
        }
        ushort[] rom = Rom();

        Run(chip, 20);

        Assert.Equal(1, chip.Peek(0x0100));
        for (uint address = Services; address <= 0xffff; address++)
        {
            chip.Write(address, 0x1234);
        }
        // DMA from RAM over the vectors.
        chip.Write(0x7a81, 0x1000);
        chip.Write(0x7a82, 0xfff0);
        chip.Write(0x7a83, 16);
        chip.Write(0x7a80, 1);
        chip.RunFrame();
        Assert.Equal(1, chip.DmaTransfers);
        Assert.Equal(rom, Rom());

        ushort[] Rom() => [.. Enumerable.Range((int)Services, 0x1000).Select(address => chip.Peek((uint)address))];
    }

    [Fact]
    public void AnUnknownEntryIsReported()
    {
        Gpl162xx chip = Chip(Call, 0xf234, Here);
        chip.StepInstruction();
        Assert.Throws<NotSupportedException>(chip.StepInstruction);
    }

    [Fact]
    public void TimerDCountsTheProgramsTimersDown()
    {
        Gpl162xx chip = Chip(Here);
        Load(chip, 0x0008, 2, 0);
        chip.Write(0x0013, 100);
        chip.Cpu.State.EnableIrq = 1;
        chip.Write(0x78da, 0xc000);
        chip.Write(0x78d8, 0x6000);

        chip.RunFrame();

        Assert.Equal(0, chip.Peek(0x0008));
        Assert.Equal(0, chip.Peek(0x0009));
        Assert.InRange(chip.Peek(0x0013), 1, 99);
        Assert.Equal(0x8000, chip.Peek(0x0012));
    }

    /// <summary>Runs until the program reaches its end, a jump to itself in RAM.</summary>
    private static void RunUntilReturned(Gpl162xx chip)
    {
        while (chip.Cpu.ProgramCounter >= Services || chip.Peek(chip.Cpu.ProgramCounter) != Here)
        {
            chip.StepInstruction();
        }
    }

    private static ulong CyclesOf(Gpl162xx chip)
    {
        ulong start = chip.Cycles;
        RunUntilReturned(chip);
        return chip.Cycles - start;
    }

    /// <summary>The times are those of a dump of the ROM, whose reads wait for the SPI clock the program selects.</summary>
    [Fact]
    public void CallsTakeTheTimeOfTheRom()
    {
        foreach ((ushort clock, ulong read, ulong page) in (ReadOnlySpan<(ushort, ulong, ulong)>)[(0x8001, 560, 11_770), (0x8003, 1808, 36_730)])
        {
            AssertTakes(read, Services, clock);
            AssertTakes(page, 0xfb4f, clock);
        }
        AssertTakes(16, 0xfbbf, 0x8001);
        AssertTakes(790, 0xfa1d, 0x8001);

        static void AssertTakes(ulong expected, uint entry, ushort clock)
        {
            Gpl162xx chip = Chip(Call, (ushort)entry, Here);
            chip.Write(0x7940, clock);
            Assert.InRange(CyclesOf(chip), expected * 97 / 100, (expected * 103 / 100) + 8);
        }
    }

    /// <summary>Programs stop all channels in a loop that counts in registers the ROM restores.</summary>
    [Fact]
    public void StoppingAChannelKeepsTheRegisters()
    {
        Gpl162xx chip = Chip(Call, 0xf7a0, Here);
        chip.Write(0x7c35, 0x7f);
        chip.Write(0x7b80, 1 << 3);
        uint[] before = [3, 0xffff, 0x1234, 0x0008, 0x5678];
        for (int register = 0; register < before.Length; register++)
        {
            chip.Cpu.State.Registers[register + 1] = (ushort)before[register];
        }

        RunUntilReturned(chip);

        for (int register = 0; register < before.Length; register++)
        {
            Assert.Equal(before[register], (uint)chip.Cpu.State.Registers[register + 1]);
        }
        Assert.Equal(0, chip.Read(PlayingChannels) & (1 << 3));
    }

    /// <summary>A played piece is decoded when the program next asks, and interrupts go on meanwhile.</summary>
    [Fact]
    public void DecodingAPieceTakesTimeOnceAndLetsInterruptsThrough()
    {
        const uint playedPieces = 0x08dd;
        Gpl162xx chip = Chip(Call, 0xfbbf, Here);
        chip.Write(0x7940, 0x8001);
        chip.Write(playedPieces, 1);
        chip.Write(0x0013, 100);
        chip.Write(0x78d8, 0x6000);
        chip.Write(0x78da, 0xfc00);
        chip.Cpu.State.EnableIrq = 1;

        Assert.InRange(CyclesOf(chip), 11_500ul, 14_000ul);

        Assert.Equal(0, chip.Peek(playedPieces));
        Assert.InRange(chip.Peek(0x0013), 1, 99);
    }

    private static Gpl162xx PlayingVoice()
    {
        // Open the voice, play it and wait.
        Gpl162xx chip = Chip(Call, 0xfa1d, Call, 0xf931, Here);
        chip.Write(0x08d3, 1);
        chip.Write(0x08d6, Voice);
        chip.Write(0x78a5, 0x7000);
        RunUntilReturned(chip);
        Assert.NotEqual(0, chip.Read(PlayingChannels) & (1 << 14));
        chip.Cpu.State.EnableFiq = 1;
        chip.Write(0x78ca, 0xf000);
        chip.Write(0x78c8, 0x6000);
        return chip;
    }

    [Fact]
    public void AVoiceEndsWithoutItsLastTwoPiecesAndSaysSo()
    {
        Gpl162xx chip = PlayingVoice();
        int samples = 0;
        // The first samples: the older one of the header, the newer one, then predictions.
        const uint waveData = 0x7c00 + (14 * 16) + 11;
        ushort before = chip.Read(waveData);
        while (chip.Read(waveData) == before)
        {
            chip.StepInstruction();
        }
        Assert.Equal(0x8001, chip.Read(waveData));
        Assert.Equal(0, chip.Peek(FinishedVoices));
        chip.RegisterAccessed = (address, _, write) => samples += write && address == waveData ? 1 : 0;

        chip.RunFrame();

        // 280 samples are four pieces of 88, the last of them short. One sample was played above.
        Assert.Equal((2 * 88) - 1, samples);
        Assert.Equal(1 << 1, chip.Peek(FinishedVoices));
        Assert.Equal(0, chip.Read(PlayingChannels) & (1 << 14));
        Assert.Equal(0, chip.Read(0x78c8));
    }

    /// <summary>A developer's dump runs in the place of the services, from its own reset vector.</summary>
    [Fact]
    public void ADumpOfTheRomRunsInsteadOfTheServices()
    {
        var rom = new ushort[0x1000];
        // r1 = 0x41; [0x100] = r1; then a jump to itself.
        ushort[] code = [0x9309, 0x0041, 0xd319, 0x0100, Here];
        code.CopyTo(rom, 0x10);
        rom[0xff7] = 0xf010;
        Gpl162xx chip = Chip(Here);

        chip.RunInternalRom(rom);
        Run(chip, 3);

        Assert.Equal(0x41, chip.Peek(0x0100));
        Assert.Equal(0xf014u, chip.Cpu.ProgramCounter);
        Assert.Throws<ArgumentException>(() => Chip(Here).RunInternalRom(rom.AsSpan(1)));
    }

    /// <summary>Only the dump's own transfers take time, wherever the fast paths last noted the program counter.</summary>
    [Fact]
    public void ADumpsTransfersTakeTheSameTimeInFramesAsInSteps()
    {
        // In RAM: r1 = 3; [SPI control] = r1; loop: [SPI data] = r1; call f010; jump to loop.
        ushort[] program = [0x9309, 0x0003, 0xd319, 0x7940, 0xd319, 0x7942, Call, 0xf010, 0xee45];
        // In the ROM: [SPI data] = r1; retf.
        ushort[] service = [0xd319, 0x7942, 0x9a90];
        var rom = new ushort[0x1000];
        service.CopyTo(rom, 0x10);
        rom[0xff7] = 0x0100;
        Gpl162xx framed = Machine();
        Gpl162xx stepped = Machine();

        AssertSameExecution(framed, stepped);

        // A turn is 5 instructions; the ROM's byte alone takes 128 cycles.
        Assert.InRange(framed.Instructions, 10_000ul, 3 * 3_200_000ul * 5 / 128);

        Gpl162xx Machine()
        {
            Gpl162xx chip = Chip(Here);
            chip.RunInternalRom(rom);
            Load(chip, 0x0100, program);
            return chip;
        }
    }

    [Fact]
    public void CheckpointsDoNotPassBetweenTheServicesAndADump()
    {
        var rom = new ushort[0x1000];
        rom[0] = Here;
        rom[0xff7] = 0xf000;
        Gpl162xx services = Chip(Here);
        Gpl162xx dump = Chip(Here);
        dump.RunInternalRom(rom);

        Assert.False(services.TryRestoreCheckpoint(dump.CreateCheckpoint(), out _));
        Assert.False(dump.TryRestoreCheckpoint(services.CreateCheckpoint(), out _));
        Assert.True(dump.TryRestoreCheckpoint(dump.CreateCheckpoint(), out string? error), error);
    }

    private static Gpl162xx PlayingSong(ushort beats = 3)
    {
        // Program 5 for part 2; a note for some beats, a drum, a delay of five beats, the end.
        byte[] image = Image(Call, 0xf56f, Here);
        Store(image, Song, [0x4205, 0x0002, 0x3c64, beats, 0x0009, 0x0700, 1, 0x1005, 0xf000]);
        Store(image, SilentSong, [0x17ff, 0xf000]);
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);
        Load(chip, 0x02a1, Song, 0);
        chip.Write(0x0032, 0x1ffe); // channel 0 is not for songs
        chip.Write(0x0111, 127);
        chip.Write(0x0177, 0xffff);
        Load(chip, 0x0199, 0x1000, 0x1100, 0x1200, 0x1300);
        chip.Write(0x019e, 0x0010);
        chip.Write(DrumRequests, 0xffff);
        for (uint part = 0; part < 16; part++)
        {
            chip.Write(0x0055 + part, 127);
            chip.Write(0x0066 + part, 0x80);
        }
        Load(chip, 0x1005, 0, 1); // the program's only range of keys
        chip.Write(0x1100, 127);
        Load(chip, 0x1200, 0, 0x1400);
        chip.Write(0x1300, 0x0100); // the recorded key's ratio
        Load(chip, 0x1408, 22050);
        Load(chip, 0x140c, 24, 0, 30, 0, 0x3c00, 0, 0, 0x7f40);
        Load(chip, 0x1414, 0x8090, 0xa0b0, 0x8090, 0xa0b0, 0xffff);
        Load(chip, 0x141e, 0x007f, 0x0000);
        chip.Write(0x78a6, 4);
        chip.Cpu.State.EnableFiq = 1;
        return chip;
    }

    private static void RunUntilANotePlays(Gpl162xx chip)
    {
        for (int i = 0; i < 100_000 && chip.Read(PlayingChannels) == 0; i++)
        {
            chip.StepInstruction();
        }
    }

    [Fact]
    public void ASongPlaysItsNotesAsksForDrumsAndEnds()
    {
        Gpl162xx chip = PlayingSong();
        Run(chip, 2);
        Assert.Equal(3, chip.Peek(SongState));
        Assert.Equal(0, chip.Read(PlayingChannels));

        RunUntilANotePlays(chip);

        Assert.Equal(1 << 1, chip.Read(PlayingChannels));
        Assert.Equal(0x1414, chip.Read(0x7c10));
        Assert.Equal(0xfff7, chip.Peek(DrumRequests));
        Assert.Equal(22050, chip.Read(0x7e14));
        for (int frame = 0; frame < 20 && chip.Peek(SongState) != 1; frame++)
        {
            chip.RunFrame();
        }
        Assert.Equal(1, chip.Peek(SongState));
        Assert.Equal(0, chip.Read(PlayingChannels));
    }

    /// <summary>Programs start a song while another plays, and leave it to the ROM to end its notes.</summary>
    [Theory]
    [InlineData(3, 1)] // the note's end was next
    [InlineData(50, 46)] // the song's events were next, in five beats
    public void NotesOfTheLastSongEndWithTheNextOne(ushort noteBeats, int expected)
    {
        Gpl162xx chip = PlayingSong(noteBeats);
        Load(chip, 0x140c, 20, 0); // the wave repeats
        RunUntilANotePlays(chip);
        Run(chip, 1); // out of the interrupt
        chip.Write(0x7b95, 1 << 1); // a steady envelope
        chip.Write(0x7c15, 127);
        chip.Write(0x02a1, SilentSong);
        chip.Cpu.SetProgramCounter(0x2e00);
        Run(chip, 2);

        int beats = 0;
        bool elapsed = false;
        for (int i = 0; i < 1_000_000 && (chip.Read(ReleasedChannels) & (1 << 1)) == 0; i++)
        {
            bool before = elapsed;
            elapsed = (chip.Read(BeatCount) & 0x4000) != 0;
            beats += elapsed && !before ? 1 : 0;
            chip.StepInstruction();
        }

        Assert.Equal(expected, beats);
        Assert.Equal(3, chip.Peek(SongState));
    }

    [Fact]
    public void ACheckpointResumesSoundsWhereTheyWere()
    {
        foreach (Gpl162xx source in (Gpl162xx[])[PlayingVoice(), PlayingSong()])
        {
            Run(source, 3000);
            byte[] checkpoint = source.CreateCheckpoint();
            Gpl162xx restored = Chip(Here);
            Assert.False(restored.TryRestoreCheckpoint(checkpoint, out _));
            restored = source.Peek(SongState) == 3 ? PlayingSong() : PlayingVoice();
            Run(restored, 9000);

            Assert.True(restored.TryRestoreCheckpoint(checkpoint, out string? error), error);

            Assert.Equal(checkpoint, restored.CreateCheckpoint());
            for (int frame = 0; frame < 2; frame++)
            {
                source.RunFrame();
                restored.RunFrame();
                Assert.Equal(source.CreateCheckpoint(), restored.CreateCheckpoint());
                Assert.Equal(source.Audio, restored.Audio);
            }
        }
    }

    [Fact]
    public void ResetSilencesEverything()
    {
        Gpl162xx chip = PlayingVoice();
        Run(chip, 3000);
        chip.Reset();
        Assert.Equal(Chip(Call, 0xfa1d, Call, 0xf931, Here).CreateCheckpoint(), chip.CreateCheckpoint());
    }

    [Fact]
    public void ResetForgetsTheNotesOfASong()
    {
        Gpl162xx chip = PlayingSong();
        RunUntilANotePlays(chip);
        Assert.NotEqual(0, chip.Read(PlayingChannels));
        Gpl162xx silent = PlayingSong();

        chip.Reset();
        silent.Reset();

        Assert.Equal(silent.CreateCheckpoint(), chip.CreateCheckpoint());
    }

    private static void AssertSameExecution(Gpl162xx batched, Gpl162xx stepped)
    {
        for (int frame = 0; frame < 3; frame++)
        {
            batched.RunFrame();
            ulong start = stepped.Frames;
            while (stepped.Frames == start)
            {
                stepped.StepInstruction();
            }
            Assert.Equal(stepped.CreateDiagnosticState(), batched.CreateDiagnosticState());
        }
    }

    /// <summary>The ROM's read uses the address the loop seems only to count.</summary>
    [Fact]
    public void ALoopThatSearchesTheFlashFindsWhatItSearches()
    {
        // loop: call f000; r2 = [0x1d]; r2 += 1; [0x1d] = r2; r1 = [4]; cmp r1, 0; je loop
        ushort[] program = [Call, (ushort)Services, 0x9511, 0x001d, 0x0441, 0xd512, 0x001d, 0x9311, 0x0004, 0x4240, 0x5e4b, Here];
        Gpl162xx batched = Searching();

        AssertSameExecution(batched, Searching());

        Assert.Equal(Voice + 1, batched.Peek(FlashAddress));

        Gpl162xx Searching()
        {
            Gpl162xx chip = Chip(program);
            Load(chip, FlashAddress, Voice - 300, 2);
            return chip;
        }
    }

    /// <summary>A wait that polls for the next sound calls the ROM each time, where nothing happens.</summary>
    [Fact]
    public void AWaitThatCallsTheRomIsSkippedExactly()
    {
        // wait: [0x7862] = r1; r2 = [0x76a0]; call fbbf; r3 = [0x12]; je wait; r3 = 0; [0x12] = r3; r4 += 1; [0x100] = r4; jmp wait
        ushort[] program =
        [
            0xd319, 0x7862, 0x9512, 0x76a0, Call, 0xfbbf, 0x9711, 0x0012, 0x5e49,
            0x9640, 0xd713, 0x0012, 0x0841, 0xd914, 0x0100, 0xee50
        ];
        Gpl162xx batched = Waiting();

        AssertSameExecution(batched, Waiting());

        Assert.True(batched.Peek(0x0100) > 20, "The timer released the wait.");
        Assert.True(batched.SkippedLoopInstructions > batched.Instructions / 2, "Most of the wait was skipped.");

        Gpl162xx Waiting()
        {
            Gpl162xx chip = Chip(program);
            chip.ConnectLcd();
            chip.Reset();
            chip.Cpu.State.EnableIrq = 1;
            chip.Write(0x78da, 0x0000);
            chip.Write(0x78d8, 0x6000);
            return chip;
        }
    }
}
