// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Peripherals.Sound;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Testing;
using Xunit;

namespace GeneralPlus.Core.Tests.Peripherals.Video;

public sealed partial class VideoRenderingTests
{
    [Fact]
    public void ColorConversionAndEffectsRespectTransparencyAndReset()
    {
        var video = new VideoRenderer(GraphicsMemory.Create(_ => 0x5555));
        Assert.Equal([0xffff0000, 0xff00ff00, 0xff0000ff, 0xffffffff, 0xff000000],
            new[] { 0x7c00, 0x03e0, 0x001f, 0x7fff, 0xfc00 }.Select(color => Shown(video, color)));
        // Fade subtracts from each expanded channel, stops at black and counts only its low byte.
        Assert.Equal((0xffe00000, 0xffe0e0e0), (Shown(video, 0x7c00, fade: 31), Shown(video, 0x7fff, fade: 31)));
        Assert.Equal(0xffff0000, Shown(video, 0x7c00, fade: 256));
        // An adjusted colour table stays with its renderer and ends with the fade.
        Assert.Equal(0xffe00000, Shown(video, 0x7c00, fade: 31));
        Assert.Equal(0xffff0000, Shown(new VideoRenderer(GraphicsMemory.Create(_ => 0x5555)), 0x7c00));
        Assert.Equal(0xffff0000, Shown(video, 0x7c00));
    }

    // The colour a renderer gives an RGB555 value, drawn as one sprite pixel of a frame.
    private static uint Shown(VideoRenderer video, int color, int fade = 0)
    {
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var sprites = new ushort[4096];
        var pixels = new uint[128 * 128];
        memory[0x7030] = (ushort)fade;
        memory[0x7042] = 3;
        palette[1] = (ushort)color;
        sprites[0] = 1;
        video.Render(memory, palette, sprites, pixels);
        return pixels[0];
    }

    [Fact]
    public void TilesAndSpritesRespectFlipsPriorityAndBlending()
    {
        Gpl951xx machine = TileMachine();
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffff0000 && machine.Pixels[7] == 0xffff0000,
            "A 4bpp tile renders an RGB555 red pixel through the banked palette.");
        Assert.True(machine.Pixels[8] == 0xff000000 && machine.Pixels[8 * 128] == 0xff000000,
            "Eight-pixel tile bounds do not spill into neighboring empty tiles.");
        machine.Bus.Write(0x7301, 0xfc00);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff000000, "Transparent palette entries retain the black backdrop.");
        machine.Bus.Write(0x7301, 0x7c00);
        machine.Bus.Write(0x7302, 0x03e0);
        machine.Bus.Write(0x7303, 0x001f);
        machine.Bus.Write(0x7304, 0x7fff);
        machine.Bus.Write(0x110, 0x2143);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffffffff && machine.Pixels[1] == 0xff0000ff
            && machine.Pixels[2] == 0xff00ff00 && machine.Pixels[3] == 0xffff0000,
            "Packed pixels preserve the reference's word-byte order and bit extraction.");
        machine.Bus.Write(0x7012, 5);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffff0000 && machine.Pixels[7] == 0xffffffff,
            "Horizontal flip reverses the complete tile strip.");
        machine.Bus.Write(0x11e, 0x2222);
        machine.Bus.Write(0x11f, 0x2222);
        machine.Bus.Write(0x7012, 9);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff00ff00, "Vertical flip selects the last source row first.");

        machine = TileMachine();
        machine.Bus.Write(0x7018, 0x1101);
        machine.Bus.Write(0x7019, 0x0a);
        machine.Bus.Write(0x701a, 0x300);
        machine.Bus.Write(0x300, 1);
        machine.Bus.Write(0x7021, 0x100);
        machine.Bus.Write(0x7311, 0x001f);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff0000ff, "Higher-priority pages draw over lower-priority pages.");
        machine.Bus.Write(0x7311, 0x801f);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffff0000, "Transparent upper pages preserve the page underneath.");
        machine.Bus.Write(0x7311, 0x001f);
        machine.Bus.Write(0x7004, 0x2201);
        machine.Bus.Write(0x7005, 0x0a);
        machine.Bus.Write(0x7006, 0x400);
        machine.Bus.Write(0x400, 1);
        machine.Bus.Write(0x7023, 0x100);
        machine.Bus.Write(0x7321, 0x03e0);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff00ff00, "The third page uses its own map, graphics base and priority.");
        machine.Bus.Write(0x7005, 0);
        machine.Bus.Write(0x7022, 0x100);
        machine.Bus.Write(0x7042, 0x0103);
        machine.Bus.Write(0x7400, 1);
        machine.Bus.Write(0x7401, 0);
        machine.Bus.Write(0x7402, 0);
        machine.Bus.Write(0x7403, 0x3001);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffff0000, "Top-left sprite positioning and priority overlay the pages.");
        machine.Bus.Write(0x7403, 0x7001);
        machine.Bus.Write(0x707e, 1);
        machine.Bus.Write(0x7400, 0x2000);
        machine.Bus.Write(0x707e, 0);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff3900bd, "Without sprite control bit 2, blended sprites use the 4-level register.");
        machine.Bus.Write(0x7042, 0x0107);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff7b007b, "Sprite control bit 2 takes a 64-level blend level from the extended attributes.");
        // The blue second page blended over the red first page, sprites off.
        machine.Bus.Write(0x7042, 0);
        machine.Bus.Write(0x7019, 0x010a);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffbd0039, "A 4-level blended page mixes at the 0x702a level.");
        machine.Bus.Write(0x7019, 0x830a);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff7b007b, "Text control bit 9 blends a page at the 64-level value in bits 10-15.");
        machine.Bus.Write(0x7019, 0x0a);
        machine.Bus.Write(0x7042, 0x0107);
        machine.Bus.Write(0x7042, 0);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff0000ff, "Clearing sprite enable leaves the underlying page visible.");
        machine.Reset();
        Assert.True(machine.Pixels.All(pixel => pixel == 0xff000000), "Machine reset clears the framebuffer to opaque black.");
    }

    [Fact]
    public void TileReadsCanCrossSoundRegisterWindows()
    {
        // Firmware can temporarily point a tile page into the sound-register
        // windows during startup. Rendering those mapped addresses must not
        // be mistaken for enabling an unsupported upper audio channel.
        foreach (ushort graphics in new ushort[] { 0x7cf0, 0x7ef0 })
        {
            Gpl951xx machine = TileMachine();
            machine.Bus.Write(0x7020, graphics);
            machine.Bus.Write(0x7300, 0x03e0);
            SpgSoundState before = ((SpgSoundProcessor)machine.Sound).CaptureState();
            machine.Render();
            SpgSoundState after = ((SpgSoundProcessor)machine.Sound).CaptureState();
            Assert.True(machine.Pixels[0] == 0xff00ff00,
                "Tile rendering can read the upper voice and phase register windows.");
            Assert.True(before.VoiceRegisters.SequenceEqual(after.VoiceRegisters)
                && before.PhaseRegisters.SequenceEqual(after.PhaseRegisters)
                && before.ChannelRates.SequenceEqual(after.ChannelRates),
                "Rendering sound registers does not change playback state.");
        }
    }

    [Fact]
    public void LineMapsRenderThroughTheLastRowBeforeFrameDelivery()
    {
        Gpl951xx machine = TileMachine();
        machine.Bus.Write(0x7013, 9);
        machine.Bus.Write(0x7015, 0x400);
        for (uint i = 0; i < 256; i++)
        {
            machine.Bus.Write(0x200 + i, 0x1000);
        }
        for (uint i = 0; i < 128; i++)
        {
            machine.Bus.Write(0x1100 + i, 0x1111);
        }
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xffff0000 && machine.Pixels[126 * 128] == 0xffff0000,
            "Indexed linemap mode renders its rows from the line-address table.");
        Assert.True(machine.Pixels[127 * 128] == 0xffff0000,
            "Linemap draws the screen's last line.");
        machine.Bus.Write(0x7013, 0x89);
        machine.Bus.Write(0x7012, 0);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff21428c, "Hi-color linemap uses direct RGB555 words instead of a palette index.");
        machine.Bus.Write(0x7012, 1);
        machine.Render();
        Assert.True(machine.Pixels[0] == 0xff10218c, "Colour field 1 reads hi-color linemap words as RGB565.");

        machine = TileMachine();
        bool frameReady = false;
        machine.RenderFrame = () =>
        {
            frameReady = machine.Frames == 0 && machine.Pixels[0] == 0xffff0000;
        };
        machine.RunFrame();
        Assert.True(frameReady && machine.Frames == 1, "The frame callback receives completed pixels before the frame counter increments.");
    }

    private static Gpl951xx TileMachine()
    {
        Gpl951xx machine = SyntheticMachine.Create(timerInterrupt: true);
        machine.Bus.Write(0x707f, 0x40);
        machine.Bus.Write(0x7020, 0x100);
        machine.Bus.Write(0x7012, 1);
        machine.Bus.Write(0x7013, 0x0a);
        machine.Bus.Write(0x7014, 0x200);
        machine.Bus.Write(0x200, 1);
        for (uint i = 0; i < 16; i++)
        {
            machine.Bus.Write(0x110 + i, 0x1111);
        }
        machine.Bus.Write(0x7301, 0x7c00);
        return machine;
    }
}
