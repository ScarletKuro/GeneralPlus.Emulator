// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    [Fact]
    public void FreeSizeSpritesUseConfiguredDimensions()
    {
        Gpl951xx machine = TileMachine();
        machine.Bus.Write(0x7013, 0);
        machine.Bus.Write(0x7022, 0x100);
        machine.Bus.Write(0x7042, 0x0101);
        machine.Bus.Write(0x707f, 0x41);
        machine.Bus.Write(0x70db, 128);
        machine.Bus.Write(0x70dc, 128);
        machine.Bus.Write(0x7400, 1);
        machine.Bus.Write(0x7401, 0);
        machine.Bus.Write(0x7402, 0);
        machine.Bus.Write(0x7403, 0x3001);
        machine.Render();
        Assert.True(machine.Pixels[(124 * 128) + 60] == 0xffff0000,
            "Free-size centered sprites use the configured width and retain the vertical origin.");
        machine.Bus.Write(0x70db, 0);
        machine.Bus.Write(0x70dc, 0);
        machine.Render();
        Assert.True(machine.Pixels[(124 * 128) + 60] == 0xff000000,
            "Unconfigured free-size dimensions retain the legacy coordinate canvas.");

        machine.Bus.Write(0x70db, 128);
        machine.Bus.Write(0x70dc, 128);
        machine.Bus.Write(0x7042, 0x0401);
        for (int sprite = 0; sprite < 4; sprite++)
        {
            uint address = 0x7400u + ((uint)sprite * 4);
            machine.Bus.Write(address, 1);
            machine.Bus.Write(address + 1, sprite % 2 == 0 ? (ushort)0x03e0 : (ushort)0x0020);
            machine.Bus.Write(address + 2, sprite < 2 ? (ushort)0x805f : (ushort)0x801f);
            machine.Bus.Write(address + 3, 0x00f1);
        }
        for (uint word = 0; word < 1024; word++)
        {
            machine.Bus.Write(0x500 + word, 0x1111);
        }
        machine.Render();
        Assert.True(machine.Pixels.Skip(128).All(pixel => pixel == 0xffff0000),
            "A four-tile 128x128 panel reaches the bottom of the screen without losing its upper half.");
    }
}
