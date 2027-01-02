// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips;
using GeneralPlus.Core.Storage;
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Devices.Profiles;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Devices.Tests.Sessions;

public sealed class Gpl162xxSessionTests
{
    private static byte[] Image()
    {
        var image = new byte[528];
        "PGandnandn"u8.CopyTo(image);
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(20), 0x400);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(24), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(64), 0xee41);
        return image;
    }

    private const string Definition = """
        {
          "id":"nand","name":"NAND","isDefault":true,"cartridge":"nand",
          "portDefaults":{"A":0},
          "eeprom":{"clock":3,"data":4},
          "buttons":{"A":[{"port":"A","bit":12,"activeLow":true}]}
        }
        """;

    private const string RomDefinition = """
        {
          "id":"rom","name":"ROM","cartridge":"rom","romSha1":["HASH"],
          "buttons":{"A":[{"port":"A","bit":4,"activeLow":true}]}
        }
        """;

    /// <summary>A parallel ROM whose reset vector leads to an endless loop at 0x9000.</summary>
    private static byte[] RomImage(int size = 1024 * 1024)
    {
        var image = new byte[size];
        if (size > 2 * 0xfff7)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0x9000);
        }
        if (size > 2 * 0x9000)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x9000), 0xee41);
        }
        return image;
    }

    private static HandheldControls Controls() => DeviceProfileCatalog.Load([("gpl162xx/nand.json", Definition)]).Fallback;

    [Fact]
    public void HeaderSelectsNandEvenWhenTheFingerprintMatchesAnSpiProfile()
    {
        byte[] image = Image();
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(image));
        var catalog = DeviceProfileCatalog.Load([
            ("gpl162xx/nand.json", Definition),
            ("gpl951xx/spi.json", $$$"""
            {"id":"spi","name":"SPI","isDefault":true,"romSha1":["{{{hash}}}"],
             "buttons":{"A":[{"port":"A","bit":0,"activeLow":true}]}}
            """)]);
        HandheldControls automatic = catalog.ResolveOrDefault(new RomImage(image), "auto");
        Assert.Null(catalog.Match(RomIdentity.Of(new RomImage(image))));
        Assert.Equal("nand", automatic.Id);
        Assert.IsType<Gpl162xx>(DeviceSession.Open(new RomImage(image), automatic, null).Machine);
        Assert.Throws<InvalidDataException>(() => catalog.Resolve(new RomImage(image), "spi"));
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), catalog.Fallback, null));

        image[^1] ^= 1;
        Assert.IsType<Gpl162xx>(DeviceSession.Open(new RomImage(image), catalog.ResolveOrDefault(new RomImage(image), "auto"), null).Machine);
    }

    /// <summary>Both chips have SPI cartridges: the header's chip decides, whatever a fingerprint or the selection says.</summary>
    [Fact]
    public void EachChipsSpiCartridgeFitsOnlyItsOwnBoards()
    {
        RomImage serial = TestMachine.SerialImage();
        var contents = new byte[1024 * 1024];
        "GP-SPIF-HEADER--0123456789abcdef"u8.CopyTo(contents);
        var direct = new RomImage(contents);
        var catalog = DeviceProfileCatalog.Load([
            ("gpl951xx/direct.json", SpiBoard("direct", isDefault: true, serial)),
            ("gpl162xx/nand.json", Definition),
            ("gpl162xx/serial.json", SpiBoard("serial", isDefault: true, direct))]);

        Assert.Equal("serial", catalog.ResolveOrDefault(serial, "auto").Id);
        Assert.Null(catalog.Match(RomIdentity.Of(serial)));
        Assert.Equal("direct", catalog.ResolveOrDefault(direct, "auto").Id);
        Assert.Null(catalog.Match(RomIdentity.Of(direct)));
        Assert.Throws<InvalidDataException>(() => catalog.Resolve(serial, "direct"));
        Assert.Throws<InvalidDataException>(() => catalog.Resolve(direct, "serial"));

        HandheldControls board = catalog.Resolve(serial, "serial");
        Assert.IsType<Gpl162xx>(DeviceSession.Open(serial, board, null).Machine);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(serial, catalog.Fallback, null));
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(direct, board, null));

        // The reference BIOS belongs to the other chip.
        Assert.False(catalog.AcceptsBootRom(serial, "auto"));
        Assert.False(catalog.AcceptsBootRom(serial, "serial"));
        Assert.True(catalog.AcceptsBootRom(direct, "auto"));
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(serial, board, null, bootRom: new byte[8192]));
    }

    [Fact]
    public void ACartridgeGetsABoardForItsStorageAlsoWithoutADefaultOne()
    {
        RomImage serial = TestMachine.SerialImage();
        var catalog = DeviceProfileCatalog.Load([
            ("gpl162xx/nand.json", Definition),
            ("gpl162xx/serial.json", SpiBoard("serial", isDefault: false, serial))]);

        Assert.Equal("serial", catalog.ResolveOrDefault(serial, "auto").Id);
        Assert.NotNull(catalog.Match(RomIdentity.Of(serial)));

        byte[] revision = [.. serial.Contents];
        revision[^1] ^= 1;
        Assert.Equal("serial", catalog.ResolveOrDefault(new RomImage(revision), "auto").Id);
        Assert.Null(catalog.Match(RomIdentity.Of(new RomImage(revision))));

        catalog = DeviceProfileCatalog.Load([("gpl162xx/nand.json", Definition)]);
        Assert.Throws<InvalidDataException>(() => catalog.ResolveOrDefault(serial, "auto"));
    }

    private static string SpiBoard(string id, bool isDefault, RomImage listed)
    {
        return $$$"""
            {"id":"{{{id}}}","name":"{{{id}}}","isDefault":{{{(isDefault ? "true" : "false")}}},"cartridge":"spi",
             "romSha1":["{{{listed.Fingerprint.Sha1}}}"],"buttons":{"A":[{"port":"A","bit":1,"activeLow":true}]}}
            """;
    }

    [Fact]
    public void AParallelRomIsRecognisedByItsFingerprintOrTheSelectedProfile()
    {
        byte[] image = RomImage();
        string hash = Convert.ToHexString(System.Security.Cryptography.SHA1.HashData(image));
        var catalog = DeviceProfileCatalog.Load([
            ("gpl162xx/nand.json", Definition),
            ("gpl162xx/rom.json", RomDefinition.Replace("HASH", hash, StringComparison.Ordinal)),
            ("gpl951xx/spi.json", """
            {"id":"spi","name":"SPI","isDefault":true,"buttons":{"A":[{"port":"A","bit":0,"activeLow":true}]}}
            """)]);
        HandheldControls automatic = catalog.ResolveOrDefault(new RomImage(image), "auto");
        Assert.NotNull(catalog.Match(RomIdentity.Of(new RomImage(image))));
        Assert.Equal("rom", automatic.Id);
        Assert.Equal(0x9000u, DeviceSession.Open(new RomImage(image), automatic, null).Machine.Cpu.ProgramCounter);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(Image()), automatic, null));

        // An unknown revision opens on a ROM board, unless the BIOS is to boot it as SPI.
        image[^1] ^= 1;
        Assert.Equal("rom", catalog.ResolveOrDefault(new RomImage(image), "auto").Id);
        Assert.Null(catalog.Match(RomIdentity.Of(new RomImage(image))));
        Assert.Equal("spi", catalog.ResolveOrDefault(new RomImage(image), "auto", hasBootRom: true).Id);
        Assert.Equal(0x9000u, DeviceSession.Open(new RomImage(image), catalog.Resolve(new RomImage(image), "rom"), null).Machine.Cpu.ProgramCounter);

        using var directory = new PersistenceTestDirectory();
        string path = Path.Combine(directory.Path, "board.bin");
        File.WriteAllBytes(path, image);
        Assert.True(catalog.AcceptsBootRom(new RomImage(image), "auto"));
        Assert.False(catalog.AcceptsBootRom(new RomImage(image), "rom"));
        Assert.Throws<InvalidDataException>(() => DeviceSession.OpenFile(catalog, "rom", path, path, null));
        Assert.Equal("rom", DeviceSession.OpenFile(catalog, "auto", path, null, null).Controls.Id);

        // Without a usable reset vector it is no ROM.
        image[(2 * 0xfff7) + 1] = 0;
        Assert.Throws<NotSupportedException>(() => DeviceSession.Open(new RomImage(image), catalog.ResolveOrDefault(new RomImage(image), "auto"), null));
    }

    [Fact]
    public void AnUnknownParallelRomGetsTheDefaultRomBoardWhateverItsName()
    {
        string second = RomDefinition.Replace("HASH", new string('0', 40), StringComparison.Ordinal);
        var catalog = DeviceProfileCatalog.Load([
            ("gpl162xx/a.json", second.Replace("\"rom\",\"name\"", "\"a\",\"name\"", StringComparison.Ordinal)),
            ("gpl162xx/b.json", second.Replace("\"rom\",\"name\"", "\"b\",\"isDefault\":true,\"name\"", StringComparison.Ordinal)
                .Replace(new string('0', 40), new string('1', 40), StringComparison.Ordinal)),
            ("gpl162xx/nand.json", Definition)]);

        Assert.Equal("b", catalog.ResolveOrDefault(new RomImage(RomImage()), "auto").Id);
        Assert.Null(catalog.Match(RomIdentity.Of(new RomImage(RomImage()))));
    }

    [Theory]
    [InlineData(128 * 1024, true)]
    [InlineData(1536 * 1024, true)]
    [InlineData(64 * 1024, false)]
    public void AFileMayHaveAnySizeTheChipCanAddress(int size, bool opens)
    {
        byte[] image = RomImage(size);
        using var directory = new PersistenceTestDirectory();
        string path = Path.Combine(directory.Path, "board.bin");
        File.WriteAllBytes(path, image);
        var catalog = DeviceProfileCatalog.Load([("gpl162xx/nand.json", Definition),
            ("gpl162xx/rom.json", RomDefinition.Replace("\"HASH\"", "", StringComparison.Ordinal))]);
        if (opens)
        {
            Assert.Equal(0x9000u, DeviceSession.OpenFile(catalog, "auto", path, null, null).Machine.Cpu.ProgramCounter);
        }
        else
        {
            Assert.Throws<InvalidDataException>(() => DeviceSession.OpenFile(catalog, "auto", path, null, null));
        }
    }

    [Fact]
    public void ABoardWithoutEepromSavesTheRunningGameAlone()
    {
        byte[] image = RomImage();
        HandheldControls controls = DeviceProfileCatalog.Load([("gpl162xx/rom.json",
            RomDefinition.Replace("\"HASH\"", "", StringComparison.Ordinal).Replace("\"cartridge\"", "\"isDefault\":true,\"cartridge\"", StringComparison.Ordinal))]).Fallback;
        var session = DeviceSession.Open(new RomImage(image), controls, null);
        var chip = Assert.IsType<Gpl162xx>(session.Machine);
        chip.Write(0x100, 0xbeef);
        session.Machine.RunFrame();
        byte[] save = session.CreateSaveContainer(0);

        var resumed = DeviceSession.Open(new RomImage(image), controls, save, CheckpointPolicy.RequireResume);
        Assert.Equal(0xbeef, Assert.IsType<Gpl162xx>(resumed.Machine).Read(0x100));
        Assert.Equal(save, resumed.CreateSaveContainer(0));
        save[^1] ^= 1;
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, save));
    }

    [Fact]
    public void HostFramePresentsTwoVerticalIntervalsAndReusesStorage()
    {
        var session = DeviceSession.Open(new RomImage(Image()), Controls(), null);
        var machine = session.Machine;
        var chip = Assert.IsType<Gpl162xx>(machine);
        var pixels = machine.Pixels;
        Assert.Equal(320 * 240, pixels.Length);
        machine.RunFrame();
        Assert.Equal(1UL, machine.Frames);
        Assert.Equal(2, chip.VerticalBlanks);
        Assert.InRange(machine.Audio.Count, 2 * 1599, 2 * 1601);
        // Storage made anew would show in every frame; the runtime may allocate once in one of them.
        long allocated = long.MaxValue;
        for (int frame = 0; frame < 4; frame++)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            machine.RunFrame();
            allocated = Math.Min(allocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, allocated);
        Assert.Same(pixels, machine.Pixels);
        machine.Reset();
        Assert.Equal(0UL, machine.Frames);
        Assert.Equal(0x420u, chip.Cpu.ProgramCounter);
        Assert.Equal(0UL, chip.Instructions);
        machine.RunFrame();
        Assert.Equal(1UL, machine.Frames);
    }

    [Fact]
    public void PinDirectionSelectsExternalContactsOrTheOutputLatch()
    {
        var session = DeviceSession.Open(new RomImage(Image()), Controls(), null);
        var inputs = new DeviceInputs(session.Machine, session.Controls);
        var chip = Assert.IsType<Gpl162xx>(session.Machine);
        Assert.Equal(0x1000, chip.Read(0x7860));
        inputs.SetButton(0, true);
        Assert.Equal(0, chip.Read(0x7860));
        chip.Write(0x7863, 0x1000);
        chip.Write(0x7862, 0x1000);
        chip.Write(0x7860, 0x1000);
        Assert.Equal(0x1000, chip.Read(0x7860));
        chip.Write(0x7862, 0);
        Assert.Equal(0, chip.Read(0x7860));
        inputs.Release();
        Assert.Equal(0x1000, chip.Read(0x7860));
    }

    [Theory]
    [InlineData(1024)]
    [InlineData(2048)]
    public void ASaveResumesTheRunningGameAndItsEeprom(int size)
    {
        string definition = Definition.Replace("\"clock\":3", $"\"clock\":3,\"size\":{size}", StringComparison.Ordinal);
        HandheldControls controls = DeviceProfileCatalog.Load([("gpl162xx/nand.json", definition)]).Fallback;
        byte[] image = Image();
        byte[] initial = new byte[size];
        initial[^1] = 9;
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, initial));
        // A save of the EEPROM alone starts the firmware with it.
        byte[] eepromOnly = Gpl162xxSession.CreateSave(image, initial);
        var session = DeviceSession.Open(new RomImage(image), controls, eepromOnly, CheckpointPolicy.Strict);
        Assert.False(session.Resumed);
        Assert.Null(session.LastRestoreError);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, eepromOnly, CheckpointPolicy.RequireResume));

        var chip = Assert.IsType<Gpl162xx>(session.Machine);
        chip.Write(0x123456, 0xbeef);
        session.Machine.RunFrame();
        session.Machine.RunFrame();
        byte[] save = session.CreateSaveContainer(42);
        Assert.Equal(9, save[48 + size - 1]);

        var resumed = DeviceSession.Open(new RomImage(image), controls, save, CheckpointPolicy.RequireResume);
        Assert.True(resumed.Resumed);
        Assert.Null(resumed.OfflineSeconds(1000));
        Assert.Equal(2UL, resumed.Machine.Frames);
        Assert.Equal(0xbeef, Assert.IsType<Gpl162xx>(resumed.Machine).Read(0x123456));
        Assert.Equal(save, resumed.CreateSaveContainer(99));
        session.Machine.RunFrame();
        resumed.Machine.RunFrame();
        Assert.Equal(session.Machine.CreateDiagnosticState(), resumed.Machine.CreateDiagnosticState());

        var cold = DeviceSession.Open(new RomImage(image), controls, save, CheckpointPolicy.ColdBoot);
        Assert.False(cold.Resumed);
        Assert.Equal(0UL, cold.Machine.Frames);
        Assert.Equal(9, cold.CreateSaveContainer(0)[48 + size - 1]);
    }

    [Fact]
    public void ACapturedSaveIsUnaffectedByTheMachineRunningOn()
    {
        var controls = Controls();
        byte[] image = Image();
        var session = DeviceSession.Open(new RomImage(image), controls, null);
        var chip = Assert.IsType<Gpl162xx>(session.Machine);
        chip.Write(0x123456, 0xbeef);
        session.Machine.RunFrame();
        byte[] expected = session.CreateSaveContainer(0);

        SaveCapture capture = session.CaptureSave(0);
        int slices = 1;
        while (!capture.Advance())
        {
            slices++;
            chip.Write(0x123456, (ushort)slices);
        }

        Assert.True(slices > 1);
        Assert.Equal(expected, capture.Finish());
        var resumed = DeviceSession.Open(new RomImage(image), controls, capture.Finish(), CheckpointPolicy.RequireResume);
        Assert.Equal(0xbeef, Assert.IsType<Gpl162xx>(resumed.Machine).Read(0x123456));
    }

    [Fact]
    public void ASaveFromOtherWiringRestartsWithItsEeprom()
    {
        byte[] image = Image();
        var session = DeviceSession.Open(new RomImage(image), Controls(), Gpl162xxSession.CreateSave(image, new byte[1024]));
        session.Machine.RunFrame();
        byte[] save = session.CreateSaveContainer(0);
        HandheldControls other = DeviceProfileCatalog.Load([("gpl162xx/nand.json",
            Definition.Replace("\"clock\":3", "\"clock\":5", StringComparison.Ordinal))]).Fallback;
        var restarted = DeviceSession.Open(new RomImage(image), other, save);
        Assert.False(restarted.Resumed);
        Assert.Equal(0UL, restarted.Machine.Frames);
        Assert.Equal(0, restarted.CreateSaveContainer(0)[48]);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), other, save, CheckpointPolicy.Strict));
    }

    [Fact]
    public void DamagedOrForeignSavesAreRejected()
    {
        var controls = Controls();
        byte[] image = Image();
        byte[] save = DeviceSession.Open(new RomImage(image), controls, null).CreateSaveContainer(0);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, save[..^1]));
        foreach (int offset in new[] { 0, 8, 20, 48 + 702, 1072, 1100, save.Length - 1 })
        {
            byte[] damaged = save.ToArray();
            damaged[offset] ^= 1;
            Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, damaged));
        }
        // Lengths that do not fit the compressed state, behind a valid digest.
        foreach (int length in new[] { -1, 0, 1, int.MaxValue })
        {
            byte[] damaged = save.ToArray();
            BinaryPrimitives.WriteInt32LittleEndian(damaged.AsSpan(1072), length);
            System.Security.Cryptography.SHA256.HashData(damaged.AsSpan(..^32), damaged.AsSpan(^32..));
            Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, damaged));
        }
        image[88] ^= 1;
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), controls, save));
    }

    [Fact]
    public void FileSessionsReadOnlyTheirSaveAndNeverReplaceTheRom()
    {
        using var directory = new PersistenceTestDirectory();
        string rom = Path.Combine(directory.Path, "board.bin");
        string save = Path.ChangeExtension(rom, ".sav");
        using (var stream = File.Create(rom))
        {
            stream.Write(Image());
            stream.SetLength(66 * 1024 * 1024);
        }
        // A dump beside the ROM is not a save.
        File.WriteAllBytes(Path.ChangeExtension(rom, ".eeprom"), new byte[1024]);
        var catalog = DeviceProfileCatalog.Load([("gpl162xx/nand.json", Definition)]);
        DeviceSession Open(string path) => DeviceSession.OpenFile(catalog, "auto", rom, null, path);
        var session = Open(save);
        Assert.Equal(0xff, session.CreateSaveContainer(0)[48]);
        File.WriteAllBytes(save, session.CreateSaveContainer(0));
        Assert.True(Open(save).Resumed);
        var contents = new byte[1024];
        contents[0] = 17;
        File.WriteAllBytes(save, Gpl162xxSession.CreateSave(File.ReadAllBytes(rom), contents));
        Assert.Equal(17, Open(save).CreateSaveContainer(0)[48]);
        Assert.Throws<InvalidDataException>(() => Open(rom));
    }

    /// <summary>A smaller EEPROM may share a port with buttons, which stay readable beside its data line.</summary>
    [Fact]
    public void AnEepromSharesItsPortWithButtons()
    {
        byte[] image = Image();
        HandheldControls controls = DeviceProfileCatalog.Load([("gpl162xx/nand.json", """
            {
              "id":"nand","name":"NAND","isDefault":true,"cartridge":"nand",
              "eeprom":{"port":"B","clock":15,"data":14,"size":512},
              "buttons":{"A":[{"port":"B","bit":7,"activeLow":true}]}
            }
            """)]).Fallback;
        var contents = new byte[512];
        contents[511] = 17;
        DeviceSession session = DeviceSession.Open(new RomImage(image), controls, Gpl162xxSession.CreateSave(image, contents));
        Gpl162xx chip = Assert.IsType<Gpl162xx>(session.Machine);
        Assert.NotNull(chip.Eeprom);
        Assert.Equal(contents, chip.Eeprom.Contents.ToArray());

        Assert.Equal(0xffff, chip.Read(0x7868));
        chip.SetButton(7, true, 1, 0);
        Assert.Equal(0xff7f, chip.Read(0x7868));

        // Start, then address the device: it acknowledges on the data line alone.
        Lines(chip, true, false);
        Lines(chip, false, false);
        for (int bit = 7; bit >= 0; bit--)
        {
            bool level = ((0xa0 >> bit) & 1) != 0;
            Lines(chip, false, level);
            Lines(chip, true, level);
            Lines(chip, false, level);
        }
        Lines(chip, false, true);
        Assert.Equal(0x3f7f, chip.Read(0x7868));

        byte[] save = session.CreateSaveContainer(0);
        Assert.True(DeviceSession.Open(new RomImage(image), controls, save).Resumed);
        Assert.Throws<InvalidDataException>(() => DeviceSession.Open(new RomImage(image), Controls(), save));

        static void Lines(Gpl162xx chip, bool clock, bool data)
        {
            chip.Write(0x786b, 0xc000);
            chip.Write(0x786a, (ushort)((clock ? 0 : 0x8000) | (data ? 0 : 0x4000)));
        }
    }

    [Theory]
    [InlineData("E", 3, 4, "D", 1024)]
    [InlineData("A", 3, 3, "D", 1024)]
    [InlineData("A", -1, 4, "D", 1024)]
    [InlineData("A", 0, 4, "A", 1024)]
    [InlineData("A", 3, 4, "E", 1024)]
    [InlineData("A", 3, 4, "D", 128)]
    public void InvalidPinAssignmentsAreRejected(string port, int clock, int data, string eepromPort, int size)
    {
        var profile = new DeviceProfile
        {
            Id = "nand", Name = "NAND", Cartridge = CartridgeFormat.Nand,
            Eeprom = new EepromProfile { Port = eepromPort, Clock = clock, Data = data, Size = size },
            Buttons = new() { ["A"] = [new InputSignal { Port = port, Bit = 0, ActiveLow = true }] }
        };
        Assert.Throws<InvalidDataException>(() => profile.Validate(ChipFamily.Gpl162xx));
    }
}
