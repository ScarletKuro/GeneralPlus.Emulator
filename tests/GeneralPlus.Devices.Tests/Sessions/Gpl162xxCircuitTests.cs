// SPDX-License-Identifier: GPL-2.0-or-later
using System.Buffers.Binary;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Sessions;

/// <summary>Boards with circuits beside the chip and its ROM.</summary>
public sealed class Gpl162xxCircuitTests
{
    private const int BankSize = 8 * 1024 * 1024;
    private const string Banks = """ "romBankPins":[{"port":"D","bit":15}], """;
    private const string Blinker = """ "blinker":{"output":{"port":"C","bit":12},"stops":[{"port":"C","bit":1}],"halfPeriod":200}, """;
    private const string AddressPins = """ "romAddressPins":true, """;
    private const string Challenge = """ "challengeChip":{"data":{"port":"A","bit":8},"clock":{"port":"A","bit":12},"mode":[{"port":"A","bit":10},{"port":"A","bit":11}]}, """;
    private const string InternalRom = """ "internalRom":true, """;
    private const string SwappedLines = """ "swappedRomAddressLines":[20,21], """;
    private const string Ram = """ "externalRam":8388608, """;
    private const string Sensor = """ "motion":{"sensor":"bma150"}, "motionSelect":{"port":"B","bit":3}, """;
    private const string Infrared = """ "link":{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"C","bit":7}}}, """;
    private const string OtherInfrared = """ "link":{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"C","bit":8}}}, """;

    private static HandheldControls Controls(string circuits) => DeviceProfileCatalog.Load([("gpl162xx/rom.json", $$"""
        {
          "id":"rom","name":"ROM","isDefault":true,"cartridge":"rom",{{circuits}}
          "buttons":{"A":[{"port":"D","bit":1,"activeLow":true}]}
        }
        """)]).Fallback;

    private static byte[] Image(int banks)
    {
        var image = new byte[banks * BankSize];
        for (int bank = 0; bank < banks; bank++)
        {
            Span<byte> part = image.AsSpan(bank * BankSize, BankSize);
            BinaryPrimitives.WriteUInt16LittleEndian(part[(2 * 0xfff7)..], 0x9000);
            BinaryPrimitives.WriteUInt16LittleEndian(part[(2 * 0x9000)..], 0xee41); // jump to self
            BinaryPrimitives.WriteUInt16LittleEndian(part[(2 * 0xa000)..], (ushort)(bank + 1));
        }
        return image;
    }

    [Fact]
    public void ASaveContinuesInTheSamePartOfTheRom()
    {
        byte[] image = Image(2);
        HandheldControls controls = Controls(Banks + Blinker);
        DeviceSession session = DeviceSession.Open(new RomImage(image), controls, null);
        Gpl162xx chip = Assert.IsType<Gpl162xx>(session.Machine);
        chip.Write(0x787b, 0x8000);
        chip.Write(0x787a, 0x8000);
        chip.Write(0x7879, 0x8000);
        chip.Write(0x7873, 0x0002);
        chip.Write(0x7872, 0x0002);
        for (int frame = 0; frame < 8; frame++)
        {
            chip.RunFrame();
        }
        Assert.Equal(2, chip.Read(0xa000));
        Assert.NotEqual(0, chip.Read(0x7870) & 0x1000);

        DeviceSession resumed = DeviceSession.Open(new RomImage(image), controls, session.CreateSaveContainer(0));

        Assert.True(resumed.Resumed);
        Gpl162xx copy = Assert.IsType<Gpl162xx>(resumed.Machine);
        Assert.Equal(2, copy.Read(0xa000));
        Assert.NotEqual(0, copy.Read(0x7870) & 0x1000);
    }

    [Fact]
    public void ASaveContinuesAtTheSamePlaceOfTheRomWithTheChipsAnswer()
    {
        byte[] image = Image(4);
        HandheldControls controls = Controls(AddressPins + Challenge);
        DeviceSession session = DeviceSession.Open(new RomImage(image), controls, null);
        Gpl162xx chip = Assert.IsType<Gpl162xx>(session.Machine);
        chip.Write(0x787b, 0x8000);
        chip.Write(0x787a, 0x8000);
        chip.Write(0x7879, 0x8000);
        chip.Write(0x7841, 0x00f8); // All shared lines but the highest carry the address.
        Assert.Equal(3, chip.Read(0xa000));
        chip.Write(0x7863, 0x1c00);
        chip.Write(0x7862, 0x1c00);
        foreach (int mode in new[] { 1, 0, 3 })
        {
            chip.Write(0x7861, (ushort)(mode << 10));
            chip.Write(0x7861, (ushort)(0x1000 | (mode << 10)));
        }
        chip.Write(0x7861, 0);
        chip.Write(0x7861, 0x1000);
        Assert.NotEqual(0, chip.Read(0x7860) & 0x0100); // The second bit of 0x5a, the answer for zero.

        DeviceSession resumed = DeviceSession.Open(new RomImage(image), controls, session.CreateSaveContainer(0));

        Assert.True(resumed.Resumed);
        Gpl162xx copy = Assert.IsType<Gpl162xx>(resumed.Machine);
        Assert.Equal(3, copy.Read(0xa000));
        Assert.NotEqual(0, copy.Read(0x7860) & 0x0100);
    }

    [Fact]
    public void ASaveKeepsTheRamAndTheSensorsSettings()
    {
        const uint bankSwitch = 0x7810;
        const uint ram = 0x220000; // The first word behind an 8 MiB ROM, through the window at bank 2.
        const byte range = 0x14;
        byte[] image = Image(1);
        HandheldControls controls = Controls(Ram + Sensor);
        DeviceSession session = DeviceSession.Open(new RomImage(image), controls, null);
        Gpl162xx chip = Assert.IsType<Gpl162xx>(session.Machine);
        chip.Write(bankSwitch, 2);
        chip.Write(ram, 0x1234);
        MotionSensor? sensor = chip.MotionSensor;
        Assert.NotNull(sensor);
        sensor.WriteRegister(range, 0x10);
        chip.RunFrame();

        DeviceSession resumed = DeviceSession.Open(new RomImage(image), controls, session.CreateSaveContainer(0));

        Assert.True(resumed.Resumed);
        Gpl162xx copy = Assert.IsType<Gpl162xx>(resumed.Machine);
        Assert.Equal(0x1234, copy.Read(ram));
        MotionSensor? restored = copy.MotionSensor;
        Assert.NotNull(restored);
        Assert.Equal(0x10, restored.ReadRegister(range));
    }

    [Fact]
    public void ASaveContinuesWithTheInternalRomAndTheExchangedLines()
    {
        const uint bootAreaSize = 0x7816;
        const uint decoderTables = 0x9000;
        const uint upperHalf = 0x20000 + 0x200000; // A21
        byte[] image = Image(1);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0x100000), 0x1234); // A20
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xfff7), 0xf800);
        BinaryPrimitives.WriteUInt16LittleEndian(image.AsSpan(2 * 0xf800), 0xee41); // jump to self
        HandheldControls controls = Controls(InternalRom + SwappedLines);
        DeviceSession session = DeviceSession.Open(new RomImage(image), controls, null);
        Gpl162xx chip = Assert.IsType<Gpl162xx>(session.Machine);
        Assert.Equal(0x1234, chip.Read(upperHalf));
        Assert.Equal(1, chip.Read(decoderTables));
        chip.Write(bootAreaSize, 7);
        chip.RunFrame();

        DeviceSession resumed = DeviceSession.Open(new RomImage(image), controls, session.CreateSaveContainer(0));

        Assert.True(resumed.Resumed);
        Gpl162xx copy = Assert.IsType<Gpl162xx>(resumed.Machine);
        Assert.Equal(0x1234, copy.Read(upperHalf));
        Assert.Equal(0xee41, copy.Read(decoderTables));
    }

    [Fact]
    public void ASmallRomRunsOnABoardWithBankPins()
    {
        DeviceSession session = DeviceSession.Open(new RomImage(Image(1)), Controls(Banks), null);
        Assert.Equal(1, Assert.IsType<Gpl162xx>(session.Machine).RomBankCount);
    }

    [Fact]
    public void CircuitsArePartOfTheBoard()
    {
        HandheldControls plain = Controls("");
        HandheldControls banked = Controls(Banks);
        HandheldControls both = Controls(Banks + Blinker);
        HandheldControls addressed = Controls(AddressPins);
        HandheldControls questioned = Controls(AddressPins + Challenge);
        HandheldControls extended = Controls(Ram);
        HandheldControls moved = Controls(Ram + Sensor);
        HandheldControls booted = Controls(InternalRom);
        HandheldControls swapped = Controls(SwappedLines);
        Assert.True(both.CanSwitchTo(Controls(Banks + Blinker)));
        Assert.True(questioned.CanSwitchTo(Controls(AddressPins + Challenge)));
        Assert.False(plain.CanSwitchTo(banked));
        Assert.False(banked.CanSwitchTo(both));
        Assert.False(plain.CanSwitchTo(addressed));
        Assert.False(addressed.CanSwitchTo(questioned));
        Assert.False(plain.CanSwitchTo(extended));
        Assert.False(extended.CanSwitchTo(moved));
        Assert.True(moved.CanSwitchTo(Controls(Ram + Sensor)));
        Assert.False(plain.CanSwitchTo(booted));
        Assert.False(plain.CanSwitchTo(swapped));
        Assert.Equal(9, new[] { plain, banked, both, addressed, questioned, extended, moved, booted, swapped }.Select(board => board.Definition.HardwareIdentity).Distinct().Count());
    }

    [Fact]
    public void InfraredWiringCannotChangeOnARunningMachineButKeepsItsSaves()
    {
        HandheldControls plain = Controls("");
        HandheldControls linked = Controls(Infrared);
        Assert.True(linked.CanSwitchTo(Controls(Infrared)));
        Assert.False(plain.CanSwitchTo(linked));
        Assert.False(linked.CanSwitchTo(plain));
        Assert.False(linked.CanSwitchTo(Controls(OtherInfrared)));

        // Releases before the link saved the same board without it.
        byte[] image = Image(1);
        DeviceSession released = DeviceSession.Open(new RomImage(image), plain, null);
        released.Machine.RunFrame();
        Assert.True(DeviceSession.Open(new RomImage(image), linked, released.CreateSaveContainer(0)).Resumed);
    }

    [Theory]
    [InlineData(""" "link":{"infrared":{"led":{"port":"D","bit":1},"receiver":{"port":"C","bit":7}}}, """)]
    [InlineData(""" "link":{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"D","bit":1}}}, """)]
    [InlineData(""" "romBankPins":[{"port":"C","bit":7}], "link":{"infrared":{"led":{"port":"C","bit":6},"receiver":{"port":"C","bit":7}}}, """)]
    [InlineData(""" "romBankPins":[{"port":"E","bit":0}], """)]
    [InlineData(""" "romBankPins":[{"port":"D","bit":1}], """)]
    [InlineData(""" "romBankPins":[{"port":"D","bit":2}], "romAddressPins":true, """)]
    [InlineData(""" "romAddressPins":true, "directions":{"up":[{"port":"D","bit":10}],"down":[{"port":"D","bit":11}],"left":[{"port":"D","bit":12}],"right":[{"port":"D","bit":13}]}, """)]
    [InlineData(""" "challengeChip":{"data":{"port":"A","bit":8},"clock":{"port":"A","bit":12},"mode":[{"port":"A","bit":10}]}, """)]
    [InlineData(""" "challengeChip":{"data":{"port":"D","bit":1},"clock":{"port":"A","bit":12},"mode":[{"port":"A","bit":10},{"port":"A","bit":11}]}, """)]
    [InlineData(""" "romBankPins":[{"port":"D","bit":4},{"port":"D","bit":4}], """)]
    [InlineData(""" "blinker":{"output":{"port":"B","bit":8},"stops":[{"port":"C","bit":1}],"halfPeriod":200}, """)]
    [InlineData(""" "blinker":{"output":{"port":"C","bit":12},"stops":[],"halfPeriod":200}, """)]
    [InlineData(""" "blinker":{"output":{"port":"C","bit":12},"stops":[{"port":"C","bit":1}],"halfPeriod":0}, """)]
    [InlineData(""" "swappedRomAddressLines":[20], """)]
    [InlineData(""" "swappedRomAddressLines":[15,20], """)]
    [InlineData(""" "swappedRomAddressLines":[20,20], """)]
    [InlineData(""" "internalRom":true, "romAddressPins":true, """)]
    [InlineData(""" "swappedRomAddressLines":null, """)]
    [InlineData(""" "romBankPins":null, """)]
    [InlineData(""" "romBankPins":[null], """)]
    [InlineData(""" "blinker":{"output":{"port":"C","bit":12},"stops":null,"halfPeriod":200}, """)]
    [InlineData(""" "blinker":{"output":null,"stops":[{"port":"C","bit":1}],"halfPeriod":200}, """)]
    [InlineData(""" "challengeChip":{"data":{"port":"A","bit":8},"clock":{"port":"A","bit":12},"mode":null}, """)]
    [InlineData(""" "challengeChip":{"data":null,"clock":{"port":"A","bit":12},"mode":[{"port":"A","bit":10},{"port":"A","bit":11}]}, """)]
    [InlineData(""" "link":{"infrared":{"led":null,"receiver":{"port":"C","bit":7}}}, """)]
    public void InvalidCircuitsAreRejected(string circuits)
    {
        Assert.Throws<InvalidDataException>(() => Controls(circuits));
    }

    [Theory]
    [InlineData("swappedRomAddressLines")]
    [InlineData("romBankPins")]
    public void MissingWiringIsRejectedOnTheOtherFamilyToo(string property)
    {
        Assert.Throws<InvalidDataException>(() => DeviceProfileCatalog.Load([("gpl951xx/board.json", $$"""
            {
              "id":"board","name":"Board","isDefault":true,"{{property}}":null,
              "buttons":{"A":[{"port":"D","bit":1,"activeLow":true}]}
            }
            """)]));
    }

    [Fact]
    public void TheOrderOfExchangedLinesIsNoPartOfTheBoard()
    {
        HandheldControls forward = Controls(SwappedLines);
        HandheldControls backward = Controls(SwappedLines.Replace("[20,21]", "[21,20]", StringComparison.Ordinal));
        Assert.True(forward.CanSwitchTo(backward));
        byte[] image = Image(1);
        DeviceSession session = DeviceSession.Open(new RomImage(image), forward, null);
        session.Machine.RunFrame();

        Assert.True(DeviceSession.Open(new RomImage(image), backward, session.CreateSaveContainer(0)).Resumed);
    }
}
