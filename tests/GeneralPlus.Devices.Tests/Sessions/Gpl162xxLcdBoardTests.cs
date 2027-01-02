// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Storage;
using GeneralPlus.Devices.Profiles;
using Xunit;

namespace GeneralPlus.Devices.Tests.Sessions;

/// <summary>Serial flash boards whose CPU feeds an LCD and asks a chip to count.</summary>
public sealed class Gpl162xxLcdBoardTests
{
    private const uint LcdIndex = 0x200000;
    private const uint LcdData = 0x20fc00;
    private const string Lcd = """ "display":{"externalLcd":true,"width":320,"height":240,"lcdBusWidth":8}, """;
    private const string FlippedLcd = """ "display":{"externalLcd":true,"width":320,"height":240,"lcdBusWidth":8,"flippedVertically":true}, """;
    private const string Counter = """ "counterChip":{"data":{"port":"A","bit":4},"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":3}}, """;
    private const string OtherCounter = """ "counterChip":{"data":{"port":"A","bit":4},"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":2}}, """;

    private static HandheldControls Controls(string circuits, string cartridge = "spi", string family = "gpl162xx") =>
        DeviceProfileCatalog.Load([($"{family}/board.json", $$"""
        {
          "id":"board","name":"Board","cartridge":"{{cartridge}}",{{circuits}}
          "buttons":{"A":[{"port":"C","bit":9,"activeLow":true}]}
        }
        """)]).Profiles[0];

    [Theory]
    [InlineData(Lcd, 239)]
    [InlineData(FlippedLcd, 0)]
    public void ASaveKeepsThePictureAndTheChipsTurn(string lcd, int line)
    {
        RomImage image = TestMachine.SerialImage();
        HandheldControls controls = Controls(lcd + Counter);
        DeviceSession session = DeviceSession.Open(image, controls, null);
        Gpl162xx chip = Assert.IsType<Gpl162xx>(session.Machine);
        // Display on, then one white pixel.
        foreach ((uint address, ushort value) in (ReadOnlySpan<(uint, ushort)>)
            [(LcdIndex, 0), (LcdIndex, 7), (LcdData, 1), (LcdData, 0x33), (LcdIndex, 0), (LcdIndex, 0x22), (LcdData, 0xff), (LcdData, 0xff)])
        {
            chip.Write(address, value);
        }
        chip.Write(0x7863, 0x0038);
        chip.Write(0x7862, 0x0030);
        chip.Write(0x7861, 0x0020);
        Assert.NotEqual(0, chip.Read(0x7860) & 0x0008);

        DeviceSession resumed = DeviceSession.Open(image, controls, session.CreateSaveContainer(0));

        Assert.True(resumed.Resumed);
        Gpl162xx copy = Assert.IsType<Gpl162xx>(resumed.Machine);
        Assert.NotEqual(0, copy.Read(0x7860) & 0x0008);
        copy.Render();
        Assert.Equal((320, 240), (copy.PixelWidth, copy.PixelHeight));
        Assert.Single(copy.Pixels, 0xffffffffu);
        Assert.Equal(0xffffffffu, copy.Pixels[line * copy.PixelWidth]);
    }

    [Fact]
    public void TheCircuitsArePartOfTheBoard()
    {
        HandheldControls controls = Controls(Lcd + Counter);
        Assert.True(controls.CanSwitchTo(Controls(Lcd + Counter)));
        Assert.False(controls.CanSwitchTo(Controls(Lcd)));
        Assert.False(controls.CanSwitchTo(Controls(FlippedLcd + Counter)));
        Assert.NotEqual(controls.Definition.HardwareIdentity, Controls(FlippedLcd + Counter).Definition.HardwareIdentity);
        Assert.False(controls.CanSwitchTo(Controls(Counter)));
        Assert.False(controls.CanSwitchTo(Controls(Lcd + OtherCounter)));
    }

    [Theory]
    [InlineData(Lcd, "rom")]
    [InlineData(Lcd, "nand")]
    [InlineData(""" "display":{"externalLcd":true,"width":320,"height":240}, """)]
    [InlineData(""" "display":{"externalLcd":true,"width":240,"height":320,"lcdBusWidth":8}, """)]
    [InlineData(FlippedLcd, "spi", "gpl951xx")]
    [InlineData(""" "display":{"flippedVertically":true}, """)]
    [InlineData(Counter, "spi", "gpl951xx")]
    [InlineData(""" "counterChip":{"data":{"port":"A","bit":4},"clock":{"port":"A","bit":4},"ready":{"port":"A","bit":3}}, """)]
    [InlineData(""" "counterChip":{"data":{"port":"C","bit":9},"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":3}}, """)]
    [InlineData(""" "counterChip":{"data":{"port":"E","bit":4},"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":3}}, """)]
    [InlineData(""" "counterChip":{"data":{"port":"B","bit":3},"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":3}}, """)]
    [InlineData(""" "counterChip":{"data":{"port":"B","bit":4},"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":3}}, """)]
    [InlineData(""" "counterChip":{"data":null,"clock":{"port":"A","bit":5},"ready":{"port":"A","bit":3}}, """)]
    public void BoardsThatCannotBeAreRejected(string circuits, string cartridge = "spi", string family = "gpl162xx")
    {
        Assert.Throws<InvalidDataException>(() => Controls(circuits, cartridge, family));
    }
}
