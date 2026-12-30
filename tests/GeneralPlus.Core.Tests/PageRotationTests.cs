// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Peripherals.Video;
using Xunit;

namespace GeneralPlus.Core.Tests;

public sealed class PageRotationTests
{
    private const uint TileMap = 0x1000;
    private const uint Graphics = 0x4000;
    private const uint Red = 0xffff0000;
    private const uint Green = 0xff00ff00;
    private const ushort Whole = 0x400;
    private const int CentreX = 160;
    private const int CentreY = 120;

    /// <summary>A 512 x 256 page of tile 2, except one 8-pixel tile 1 whose corner is at (184, 128).</summary>
    private static uint[] Render(ushort cosine, ushort sine, ushort control = 0x2a, ushort positionX = CentreX)
    {
        const uint Marked = TileMap + (16 * 64) + 23;
        var video = new VideoRenderer(GraphicsMemory.Create(address => address switch
        {
            Marked => 1,
            >= TileMap and < TileMap + (64 * 32) => 2,
            >= Graphics + 8 and < Graphics + 16 => 0x5555,
            >= Graphics + 16 and < Graphics + 24 => 0xaaaa,
            _ => 0,
        }));
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7008] = positionX;
        memory[0x7009] = CentreY;
        memory[0x700a] = CentreX;
        memory[0x700b] = CentreY;
        memory[0x700d] = control;
        memory[0x700e] = (ushort)TileMap;
        memory[0x7024] = (ushort)(Graphics / 64);
        memory[0x7028] = cosine;
        memory[0x7029] = sine;
        palette[1] = 0x7c00;
        palette[2] = 0x03e0;

        video.Render(memory, palette, new ushort[4096], pixels, 320, 240, extendedPages: true);
        return pixels;
    }

    [Theory]
    [InlineData(Whole, 0, 0)]
    [InlineData(Whole / 2, 80, 60)]
    public void ABitmapZoomsAboutItsCentre(ushort cosine, int left, int top)
    {
        var video = new VideoRenderer(GraphicsMemory.Create(address => address == Graphics + (top * 160) + (left / 2) ? (ushort)1 : (ushort)0));
        var memory = new ushort[0x9000];
        var palette = new ushort[4096];
        var pixels = new uint[320 * 240];
        memory[0x7000] = memory[0x7002] = CentreX;
        memory[0x7001] = memory[0x7003] = CentreY;
        memory[0x7004] = 0x0033; // 320 pixels per line, one byte each
        memory[0x7005] = 0x002b;
        memory[0x7023] = (ushort)(Graphics / 64);
        palette[1] = 0x7c00;

        video.Render(memory, palette, new ushort[4096], pixels, 320, 240, extendedPages: true,
            thirdPageRotation: [cosine, 0]);

        int width = Whole / cosine;
        Assert.Equal((0, 0, width - 1, width - 1), Bounds(pixels));
    }

    private static (int Left, int Top, int Right, int Bottom) Bounds(uint[] pixels)
    {
        int[] marked = [.. Enumerable.Range(0, pixels.Length).Where(index => pixels[index] == Red)];
        Assert.NotEmpty(marked);
        return (marked.Min(index => index % 320), marked.Min(index => index / 320),
            marked.Max(index => index % 320), marked.Max(index => index / 320));
    }

    [Fact]
    public void AnUnturnedPageShowsItsPositionAtTheOffset()
    {
        Assert.Equal((184, 128, 191, 135), Bounds(Render(Whole, 0)));
        Assert.Equal((174, 128, 181, 135), Bounds(Render(Whole, 0, positionX: CentreX + 10)));
    }

    // The mark lies right of and below the middle; a quarter turn clockwise takes it below and left.
    [Fact]
    public void APositiveSineTurnsThePageClockwise()
    {
        (int left, int top, int right, int bottom) = Bounds(Render(0, Whole));

        Assert.InRange(left, CentreX - 16, CentreX - 14);
        Assert.InRange(right, CentreX - 9, CentreX - 7);
        Assert.InRange(top, CentreY + 23, CentreY + 25);
        Assert.InRange(bottom, CentreY + 30, CentreY + 32);
    }

    [Fact]
    public void ASmallerCosineEnlargesThePage()
    {
        Assert.Equal((208, 136, 223, 151), Bounds(Render(Whole / 2, 0)));
    }

    [Theory]
    [InlineData(0x0400, 0x400)]
    [InlineData(0x0c00, -0x400)]
    [InlineData(0x07ff, 0x7ff)]
    [InlineData(0x1020, 0x800)]
    [InlineData(0x1fe0, -0x800)]
    public void StepsAreSignedAndCoarseOnesCountIn64ths(ushort value, int step)
    {
        Assert.Equal(step, VideoRenderer.RotationStep(value));
    }

    // Without the control bit the position registers scroll the page and the others do nothing.
    [Fact]
    public void OtherPagesOnlyScroll()
    {
        Assert.Equal((24, 8, 31, 15), Bounds(Render(0, Whole, control: 0x0a)));
    }
}
