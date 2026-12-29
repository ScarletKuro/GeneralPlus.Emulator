// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.External;
using Xunit;

namespace GeneralPlus.Core.Tests.Chips.Gpl951;

public sealed partial class HardwareTests
{
    [Fact]
    public void WideFlashAddressesReachTheFinalBankAndSurviveRestore()
    {
        var image = new byte[0x2000000];
        image[0x1000000] = 0x34;
        image[0x1000001] = 0x12;
        image[^2] = 0x78;
        image[^1] = 0x56;
        const uint resource = 0x4c2400;
        int resourceOffset = (int)((resource - 0x9000) * 2);
        image[resourceOffset] = 0x10;
        image[resourceOffset + 2] = 0x24;
        for (int index = 0; index < 16; index++)
        {
            image[resourceOffset + 0x200 + (index * 2)] = 0x11;
            image[resourceOffset + 0x201 + (index * 2)] = 0x11;
        }
        var machine = new Gpl951xx(flashImage: image);
        SpiFlash flash = machine.Bus.Flash;
        Assert.True(flash.ReadWord(0x1000000) == 0x1234,
            "A 32 MiB chip reads above 16 MiB without aliasing the lower flash.");
        Assert.True(flash.ReadWord(0x1fffffe) == 0x5678 && flash.ReadWord(0x2000000) == 0,
            "Flash wraps at its physical capacity rather than a fixed 8 MiB boundary.");
        flash.Begin(0x9f);
        Assert.True(flash.Transfer(0) == 0xc2 && flash.Transfer(0) == 0x20 && flash.Transfer(0) == 0x19,
            "JEDEC identification reports the attached chip's density.");
        machine.Bus.Write(0x7810, 4);
        Assert.True(machine.Bus.Read(0x209000) == 0x1234,
            "The banked CPU window reaches the upper half of a 32 MiB chip.");
        machine.Bus.Write(0x7810, 8);
        Assert.True(machine.Bus.Read(0x208fff) == 0x5678, "The final XIP bank reaches the end of the chip.");
        flash.Begin(0x03);
        flash.Transfer(0x90);
        flash.Transfer(0);
        flash.Transfer(0);
        byte[] checkpoint = machine.CreateCheckpoint();
        Assert.True(machine.TryRestoreCheckpoint(checkpoint, out _),
            "The existing checkpoint layout accepts valid SPI addresses above 8 MiB.");
        foreach (byte command in new byte[] { 0x13, 0xec })
        {
            machine.Bus.Write(0x7b42, 0);
            machine.Bus.Write(0x7b43, 0);
            machine.Bus.Write(0x7b44, 0x100);
            machine.Bus.Write(0x7b48, 2);
            machine.Bus.Write(0x7b41, command);
            machine.Bus.Write(0x7b46, 0);
            Assert.True(machine.Bus.Read(0x7b46) == 0x1234,
                "Four-byte SPI reads clock the high address byte through the controller.");
        }
        machine.Bus.Write(0x7810, 1);
        Assert.True(machine.Bus.ReadDevice(resource) == 0x10 && machine.Bus.Read(resource) == 0,
            "DMA/video retain explicit extended addresses while CPU reads keep their 22-bit window.");
        machine.Bus.Write(0x7a81, (ushort)(resource & 0xffff));
        machine.Bus.Write(0x7a84, (ushort)(resource >> 16));
        machine.Bus.Write(0x7a82, 0x100);
        machine.Bus.Write(0x7a83, 2);
        machine.Bus.Write(0x7a80, 1);
        Assert.True(machine.Bus.Read(0x100) == 0x10 && machine.Bus.Read(0x101) == 0x24,
            "DMA copies an upper-ROM resource header without aliasing unrelated lower-ROM bytes.");
        machine.Bus.Write(0x123, 0x4567);
        machine.Bus.WriteDevice(0x400123, 0xdead);
        Assert.True(machine.Bus.Read(0x400123) == 0x4567,
            "An extended XIP write cannot wrap into internal RAM.");
        uint graphics = resource + 0x100 - 16;
        machine.Bus.Write(0x707f, 0x41);
        machine.Bus.Write(0x7042, 0x103);
        machine.Bus.Write(0x7022, (ushort)(graphics & 0xffff));
        machine.Bus.Write(0x702d, (ushort)(graphics >> 16));
        machine.Bus.Sprites[0] = 1;
        machine.Bus.Sprites[3] = 1;
        machine.Bus.Palette[1] = 0x7c00;
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffff0000,
            "The renderer fetches upper-ROM sprite pixels through the extended device address path.");
    }
}
