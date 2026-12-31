// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Diagnostics.Video;
using Xunit;

namespace GeneralPlus.Diagnostics.Tests;

public sealed class VideoInspectorTests
{
    private const int TileMap = 0x1000;
    private const int AttributeMap = 0x1800;
    private const int Graphics = 0x2000;

    /// <summary>
    /// Random pages and sprites, blended, scrolled, compressed and with the board's panel turned: what the
    /// inspector names as shown gives the colour drawn, and the named map entry is the one the pixel comes from.
    /// </summary>
    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 90)]
    [InlineData(3, 180)]
    [InlineData(4, 270)]
    [InlineData(5, 0)]
    [InlineData(6, 0)]
    public void ThePictureComesFromTheSourcesNamed(int seed, int rotation)
    {
        var random = new Random(seed);
        Gpl951xx machine = Machine(random, rotation);
        ushort[] memory = machine.Bus.Memory;
        // Tile pages 1 and 2 of 16-colour tiles over all map lines, with the tiles' own attributes.
        foreach (int page in new[] { 0x7012, 0x7018 })
        {
            memory[page] = (ushort)(1 | (random.Next(4) << 12));
            memory[page + 1] = 0x08;
            memory[page + 2] = TileMap;
            memory[page + 3] = AttributeMap;
        }
        memory[0x7013] |= (ushort)(seed == 5 ? 0x60 : 0x10);
        memory[0x7010] = (ushort)random.Next(512);
        memory[0x7011] = (ushort)random.Next(256);
        memory[0x7016] = (ushort)random.Next(512);
        memory[0x7017] = (ushort)random.Next(256);
        memory[0x701c] = 0x28;
        for (int line = 0; line < 256; line++)
        {
            memory[0x7100 + line] = (ushort)random.Next(-40, 40);
            memory[0x7200 + line] = (ushort)random.Next(0x50, 0x120);
        }
        memory[0x7042] = 3;
        for (int sprite = 0; sprite < 160; sprite++)
        {
            machine.Bus.Sprites[sprite * 4] = (ushort)random.Next(1, 8);
            machine.Bus.Sprites[(sprite * 4) + 1] = (ushort)random.Next(-20, 180);
            machine.Bus.Sprites[(sprite * 4) + 2] = (ushort)random.Next(-20, 120);
            machine.Bus.Sprites[(sprite * 4) + 3] = (ushort)((random.Next(0x8000) & 0x7f5d) | (1 & ~2));
        }
        machine.Render();
        var video = new VideoInspector(machine);
        Assert.Equal(machine.Pixels, video.Picture());

        int tiles = 0;
        int sprites = 0;
        int covered = 0;
        for (int sample = 0; sample < 60; sample++)
        {
            int x = random.Next(machine.PixelWidth);
            int y = random.Next(machine.PixelHeight);
            VideoPixel pixel = video.Pixel(x, y);
            Assert.Equal(machine.Pixels[(y * machine.PixelWidth) + x], pixel.Shown);
            Assert.Equal(pixel.Shown, pixel.Drawn);
            Assert.Equal(pixel.Shown, Mixed(pixel));
            covered += pixel.Sources.Count(source => !source.Visible);
            sprites += pixel.Sources.Count(source => source.Sprite is not null);
            foreach (VideoSource source in pixel.Sources.Where(source => source.Visible && source.Tile is not null))
            {
                Assert.NotNull(source.Tile);
                // Emptying the map entry named takes the source away; the machine draws no tile 0.
                ushort before = memory[source.Tile.MapAddress];
                Assert.Equal(before, source.Tile.Number);
                memory[source.Tile.MapAddress] = 0;
                Assert.DoesNotContain(new VideoInspector(machine).Pixel(x, y).Sources,
                    other => other.Page?.Number == source.Page?.Number);
                memory[source.Tile.MapAddress] = before;
                tiles++;
            }
        }
        Assert.True(tiles > 10 && sprites > 10 && covered > 10, $"{tiles} tiles, {sprites} sprites, {covered} covered");
    }

    /// <summary>A 25-bit palette keeps red and transparency in other banks: sources, their colours and their tiles are still found.</summary>
    [Theory]
    [InlineData(5)]
    [InlineData(31)]
    [InlineData(200)]
    public void APixelOfAWidePaletteNamesItsEntryAndColor(int entry)
    {
        byte[] image = new byte[64 * 528];
        "PGandnandn"u8.CopyTo(image);
        // Load one page to 0x300.
        image[21] = 3;
        image[24] = 1;
        var machine = new Gpl162xx(image);
        for (uint i = 0; i < 64 * 32; i++)
        {
            machine.Write(TileMap + i, 1);
        }
        for (uint i = 0; i < 0x100; i++)
        {
            machine.Write(Graphics + i, (ushort)(entry * 0x0101));
        }
        // Green and blue in the first bank, red in the third.
        machine.Write(0x703a, 0x02);
        machine.Write(0x7300 + (uint)entry, 0x80f8);
        machine.Write(0x703a, 0x0a);
        machine.Write(0x7300 + (uint)entry, 0x0078);
        machine.Write(0x7012, 3);
        machine.Write(0x7013, 0x0a);
        machine.Write(0x7014, TileMap);
        machine.Write(0x7020, Graphics / 64);
        machine.Render();

        var video = new VideoInspector(machine);
        VideoPixel pixel = video.Pixel(20, 10);
        VideoSource source = Assert.Single(pixel.Sources);
        Assert.Equal(entry, source.PaletteIndex);
        Assert.Equal(0x3e1f, source.Color);
        Assert.Equal(pixel.Shown, Mixed(pixel));
        Assert.NotNull(source.Tile);
        Assert.Equal((uint)(TileMap + 64 + 2), source.Tile.MapAddress);
        Assert.Equal(machine.Pixels, video.PagePicture(video.Pages[0]));
    }

    /// <summary>The fourth page of a GPL162xx turned a quarter: the map entry named is the one at the pixel.</summary>
    [Fact]
    public void ATurnedPageNamesTheTileUnderThePixel()
    {
        var random = new Random(1);
        byte[] image = new byte[64 * 528];
        "PGandnandn"u8.CopyTo(image);
        // Load one page to 0x300.
        image[21] = 3;
        image[24] = 1;
        var machine = new Gpl162xx(image);
        for (uint i = 0; i < 64 * 32; i++)
        {
            machine.Write(TileMap + i, (ushort)random.Next(1, 8));
        }
        for (uint i = 0; i < 0x100; i++)
        {
            machine.Write(Graphics + i, 0x1111);
        }
        machine.Write(0x7300, 0x8000);
        machine.Write(0x7301, 0x7c00);
        machine.Write(0x7008, 160);
        machine.Write(0x7009, 120);
        machine.Write(0x700a, 160);
        machine.Write(0x700b, 120);
        machine.Write(0x700c, 1);
        machine.Write(0x700d, 0x2a);
        machine.Write(0x700e, TileMap);
        machine.Write(0x7024, Graphics / 64);
        // A quarter turn: no cosine, a whole sine.
        machine.Write(0x7028, 0);
        machine.Write(0x7029, 0x400);
        machine.Render();
        var cells = new HashSet<(int, int)>();
        for (int sample = 0; sample < 30; sample++)
        {
            int x = random.Next(machine.PixelWidth);
            int y = random.Next(machine.PixelHeight);
            VideoSource source = Assert.Single(new VideoInspector(machine).Pixel(x, y).Sources);
            Assert.NotNull(source.Tile);
            // Another tile, whose graphics are empty, takes the pixel away.
            ushort before = machine.Peek(source.Tile.MapAddress);
            Assert.Equal(before, source.Tile.Number);
            machine.Write(source.Tile.MapAddress, 0x40);
            Assert.Empty(new VideoInspector(machine).Pixel(x, y).Sources);
            machine.Write(source.Tile.MapAddress, before);
            cells.Add((source.Tile.Column, source.Tile.Row));
        }
        Assert.True(cells.Count > 20);
    }

    [Fact]
    public void LayersShowApartAndMarkWhatTheyLeaveOpen()
    {
        Gpl951xx machine = Machine(new Random(1), 0);
        ushort[] memory = machine.Bus.Memory;
        memory[0x7012] = 1;
        memory[0x7013] = 0x0a;
        memory[0x7014] = TileMap;
        memory[0x7030] = 0x20;
        Array.Clear(memory, TileMap, 0x800);
        memory[TileMap + 64 + 2] = 1;
        Array.Fill(memory, (ushort)0x3333, Graphics + 16, 16);
        machine.Bus.Palette[3] = 0x7c00;
        machine.Bus.Sprites[0] = 1;
        machine.Bus.Sprites[1] = 20;
        machine.Bus.Sprites[2] = 8;
        machine.Bus.Sprites[3] = 0x1101;
        machine.Bus.Sprites[5] = 40;
        machine.Bus.Palette[0x13] = 0x001f;
        memory[0x7042] = 3;
        machine.Render();
        var video = new VideoInspector(machine);

        uint[] page = video.PagePicture(video.Pages[0]);
        uint[] sprites = video.SpritePicture();

        Assert.Equal(0xffff0000, page[(8 * machine.PixelWidth) + 20]);
        Assert.Equal(0xffff00ff, page[(8 * machine.PixelWidth) + 24]);
        Assert.Equal(0xff0000ff, sprites[(8 * machine.PixelWidth) + 20]);
        Assert.Equal(0xffff00ff, sprites[(8 * machine.PixelWidth) + 19]);
        Assert.Equal([64], video.SpriteCoverage());
        VideoPixel pixel = video.Pixel(20, 8);
        Assert.Equal(0xff0000df, pixel.Shown);
        Assert.Collection(pixel.Sources,
            source =>
            {
                Assert.True(source.Visible);
                Assert.NotNull(source.Sprite);
                Assert.Equal((0, 20, 8, 1u), (source.Sprite.Index, source.Sprite.X, source.Sprite.Y, source.Sprite.Tile));
                Assert.Equal(0x13, source.PaletteIndex);
            },
            source =>
            {
                Assert.False(source.Visible);
                Assert.NotNull(source.Tile);
                Assert.Equal((2, 1, 1u, (uint)Graphics + 16), (source.Tile.Column, source.Tile.Row, source.Tile.Number, source.Tile.GraphicsAddress));
                Assert.Equal(3, source.PaletteIndex);
            });
        Assert.Empty(video.Pixel(0, 0).Sources);

        // A changed colour in the copied state shows in the picture and in the source alike.
        video.State.Registers[0x7030] = 0;
        video.State.Palette[0x13] = 0x03e0;
        pixel = video.Pixel(20, 8);
        Assert.Equal(0xff00ff00, pixel.Drawn);
        Assert.Equal(0x03e0, pixel.Sources[0].Color);
    }

    /// <summary>A bitmap of colours over a red tile page: only RGB555 has transparent pixels, and black is a colour.</summary>
    [Theory]
    [InlineData(0x8000, false, false, 0xffff0000)]
    [InlineData(0xffff, false, false, 0xffff0000)]
    [InlineData(0x0000, false, true, 0xff000000)]
    [InlineData(0x4000, false, true, 0xff840000)]
    [InlineData(0x001f, false, true, 0xff0000ff)]
    [InlineData(0x8000, true, true, 0xff840000)]
    [InlineData(0x0000, true, true, 0xff000000)]
    public void ABitmapOfColorsHidesWhatIsUnderItOnlyWhereItIsOpaque(int word, bool rgb565, bool opaque, uint shown)
    {
        const int Bitmap = 0x4000;
        Gpl951xx machine = Machine(new Random(1), 0);
        ushort[] memory = machine.Bus.Memory;
        Array.Fill(memory, (ushort)1, TileMap, 0x800);
        Array.Fill(memory, (ushort)0x3333, Graphics + 16, 16);
        machine.Bus.Palette[3] = 0x7c00;
        memory[0x7012] = 1;
        memory[0x7013] = 0x0a;
        memory[0x7014] = TileMap;
        // The lines' addresses are zero: each shows the segment's first words.
        Array.Clear(memory, 0x3000, 0x800);
        Array.Fill(memory, (ushort)word, Bitmap, 512);
        memory[0x7018] = (ushort)(0x1000 | (rgb565 ? 1 : 0));
        memory[0x7019] = 0x89;
        memory[0x701a] = 0x3000;
        memory[0x701b] = 0x3400;
        memory[0x7021] = Bitmap / 64;
        machine.Render();
        var video = new VideoInspector(machine);

        VideoPixel pixel = video.Pixel(20, 8);

        Assert.Equal((shown, shown), (pixel.Shown, pixel.Drawn));
        Assert.Equal(opaque ? [1, 0] : [0], pixel.Sources.Select(source => Array.IndexOf(video.Pages, source.Page)));
        Assert.Equal(!opaque, pixel.Sources[^1].Visible);
        Assert.Equal(opaque ? shown : 0xffff00ff, video.PagePicture(video.Pages[1])[(8 * machine.PixelWidth) + 20]);
    }

    [Fact]
    public void InspectingLeavesTheMachineAsItWas()
    {
        var random = new Random(7);
        Gpl951xx machine = Machine(random, 0);
        machine.Bus.Memory[0x7012] = 1;
        machine.Bus.Memory[0x7013] = 0x08;
        machine.Bus.Memory[0x7042] = 3;
        machine.Bus.Sprites[0] = 1;
        machine.Render();
        byte[] before = machine.CreateDiagnosticState();
        uint[] pixels = [.. machine.Pixels];

        var video = new VideoInspector(machine);
        video.Pixel(5, 5);
        video.SpriteCoverage();
        video.PagePicture(video.Pages[0]);

        Assert.Equal(before, machine.CreateDiagnosticState());
        Assert.Equal(pixels, machine.Pixels);
    }

    [Fact]
    public void ABoardWithAnExternalLcdHasNoPpuPicture()
    {
        Gpl951xx machine = TestMachine.Create();
        machine.ConfigureDisplay(128, 128, externalLcd: true);
        Assert.Throws<NotSupportedException>(() => new VideoInspector(machine));
    }

    private static Gpl951xx Machine(Random random, int rotation)
    {
        Gpl951xx machine = TestMachine.Create();
        machine.ConfigureDisplay(160, 120);
        machine.DisplayRotation = rotation;
        ushort[] memory = machine.Bus.Memory;
        Array.Clear(memory, 0x7000, 0x80);
        Array.Clear(machine.Bus.Sprites);
        for (int i = 0; i < 0x800; i++)
        {
            memory[TileMap + i] = (ushort)random.Next(8);
            memory[AttributeMap + i] = (ushort)random.Next(0x10000);
            // Runs of a pixel, some of them transparent.
            memory[Graphics + i] = (ushort)(random.Next(3) == 0 ? 0 : random.Next(0x10000));
        }
        foreach (int segment in new[] { 0x7020, 0x7021, 0x7022 })
        {
            memory[segment] = Graphics / 64;
        }
        memory[0x702a] = 1;
        // The PPU draws no tile 0.
        memory[0x707f] = 2;
        for (int i = 0; i < 0x400; i++)
        {
            machine.Bus.Palette[i] = (ushort)(i % 16 == 0 ? 0x8000 : random.Next(0x8000));
        }
        return machine;
    }

    // The sources put back together, from the bottom.
    private static uint Mixed(VideoPixel pixel)
    {
        int red = 0;
        int green = 0;
        int blue = 0;
        foreach (VideoSource source in pixel.Sources.Where(source => source.Visible).Reverse())
        {
            int level = source.Blend ? 16 : 32;
            red = (((32 - level) * red) + (level * ((source.Color >> 10) & 31))) >> 5;
            green = (((32 - level) * green) + (level * ((source.Color >> 5) & 31))) >> 5;
            blue = (((32 - level) * blue) + (level * (source.Color & 31))) >> 5;
        }
        return 0xff000000 | (uint)((((red << 3) | (red >> 2)) << 16) | (((green << 3) | (green >> 2)) << 8) | (blue << 3) | (blue >> 2));
    }
}
