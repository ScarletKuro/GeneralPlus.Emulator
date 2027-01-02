// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.External;
using GeneralPlus.Core.Storage;
using Xunit;

namespace GeneralPlus.Core.Tests.External;

public sealed class IndexedLcdControllerTests
{
    private const int Width = IndexedLcdController.PanelHeight;
    private const int Height = IndexedLcdController.PanelWidth;
    private const uint Black = 0xff000000;
    private const uint Red = 0xffff0000;
    private const ushort RedPixel = 0xf800;
    private const ushort DownThenRight = 0x0038;
    private const ushort RightThenDown = 0x0030;
    private const ushort LeftThenUp = 0x0000;

    private static void Set(IndexedLcdController lcd, byte register, ushort value)
    {
        Select(lcd, register);
        Data(lcd, value);
    }

    private static void Select(IndexedLcdController lcd, byte register)
    {
        lcd.WriteIndex(0);
        lcd.WriteIndex(register);
    }

    private static void Data(IndexedLcdController lcd, ushort value)
    {
        lcd.WriteData((byte)(value >> 8));
        lcd.WriteData((byte)value);
    }

    private static uint[] Picture(IndexedLcdController lcd)
    {
        var pixels = new uint[Width * Height];
        lcd.Render(pixels);
        return pixels;
    }

    private static IndexedLcdController Shown()
    {
        var lcd = new IndexedLcdController();
        Set(lcd, 0x07, 0x0133);
        return lcd;
    }

    /// <summary>Three red pixels from the window's first corner, or its last when the address runs backwards.</summary>
    [Theory]
    [InlineData(RightThenDown, 10, 20, new[] { 10, 20, 11, 20, 10, 21 })]
    [InlineData(DownThenRight, 10, 20, new[] { 10, 20, 10, 21, 11, 20 })]
    [InlineData(LeftThenUp, 11, 21, new[] { 11, 21, 10, 21, 11, 20 })]
    public void PixelsFollowTheWindowInTheChosenOrder(ushort mode, int column, int row, int[] expected)
    {
        IndexedLcdController lcd = Shown();
        Set(lcd, 0x50, 10);
        Set(lcd, 0x51, 11);
        Set(lcd, 0x52, 20);
        Set(lcd, 0x53, 21);
        Set(lcd, 0x03, mode);
        Set(lcd, 0x20, (ushort)column);
        Set(lcd, 0x21, (ushort)row);
        Select(lcd, 0x22);
        for (int i = 0; i < 3; i++)
        {
            Data(lcd, RedPixel);
        }

        uint[] picture = Picture(lcd);

        Assert.Equal(3, picture.Count(pixel => pixel == Red));
        foreach (int[] pixel in expected.Chunk(2))
        {
            // The panel lies on its side: its rows are the picture's columns.
            Assert.Equal(Red, picture[((Height - 1 - pixel[0]) * Width) + pixel[1]]);
        }
    }

    /// <summary>Programs set bits above those an address has.</summary>
    [Fact]
    public void AddressesKeepOnlyTheirOwnBits()
    {
        IndexedLcdController lcd = Shown();
        Set(lcd, 0x50, 0xd000);
        Set(lcd, 0x51, 0xd001);
        Set(lcd, 0x52, 0xfe00);
        Set(lcd, 0x53, 0xff3f);
        Set(lcd, 0x20, 0xd001);
        Set(lcd, 0x21, 0xff3f);
        Set(lcd, 0x03, RightThenDown);
        Select(lcd, 0x22);
        // The window's last pixel, then its first.
        Data(lcd, RedPixel);
        Data(lcd, RedPixel);

        uint[] picture = Picture(lcd);

        Assert.Equal(Red, picture[((Height - 2) * Width) + Width - 1]);
        Assert.Equal(Red, picture[(Height - 1) * Width]);
        Assert.Equal(2, picture.Count(pixel => pixel == Red));
    }

    /// <summary>A program sends such a panel's lines from the other end, and its picture is the usual one.</summary>
    [Fact]
    public void AFlippedPanelShowsItsLinesInTheOppositeOrder()
    {
        var lcd = new IndexedLcdController(flipped: true);
        Set(lcd, 0x07, 0x0133);
        Set(lcd, 0x03, DownThenRight);
        Set(lcd, 0x21, 5);
        Select(lcd, 0x22);
        Data(lcd, RedPixel);

        uint[] picture = Picture(lcd);

        Assert.Single(picture, Red);
        Assert.Equal(Red, picture[5]);
    }

    [Theory]
    [InlineData(0x0133)]
    [InlineData(0x0100)] // all there is on some controllers
    public void ThePanelIsBlankUntilItIsSwitchedOn(ushort control)
    {
        var lcd = new IndexedLcdController();
        Select(lcd, 0x22);
        Data(lcd, 0xffff);
        Assert.DoesNotContain(0xffffffffu, Picture(lcd));
        Set(lcd, 0x07, control);
        Assert.Single(Picture(lcd), 0xffffffffu);
    }

    private static Gpl162xx Board()
    {
        var image = new byte[1 << 20];
        "PGpssiipps"u8.CopyTo(image);
        image[22] = 3;
        image[24] = 2;
        var chip = new Gpl162xx(image, CartridgeFormat.Spi);
        chip.ConnectLcd();
        return chip;
    }

    [Fact]
    public void ABoardShowsWhatTheCpuWritesAndACheckpointKeepsIt()
    {
        Gpl162xx saved = Board();
        foreach ((uint address, ushort value) in (ReadOnlySpan<(uint, ushort)>)
            [(0x200000, 0), (0x200000, 7), (0x20fc00, 1), (0x20fc00, 0x33), (0x200000, 0), (0x200000, 0x22), (0x20fc00, 0xf8)])
        {
            saved.Write(address, value);
        }
        byte[] checkpoint = saved.CreateCheckpoint();
        Gpl162xx running = Board();
        running.Write(0x200000, 0);

        Assert.True(running.TryRestoreCheckpoint(checkpoint, out string? error), error);

        // The second half of the pixel.
        running.Write(0x20fc00, 0);
        running.Render();
        Assert.Equal((Width, Height), (running.PixelWidth, running.PixelHeight));
        Assert.Equal(Red, running.Pixels[(Height - 1) * Width]);
        Assert.Equal(1, running.Pixels.Count(pixel => pixel != Black));
        running.Reset();
        Assert.All(running.Pixels, pixel => Assert.Equal(Black, pixel));
        running.Render();
        Assert.All(running.Pixels, pixel => Assert.Equal(Black, pixel));
    }

    /// <summary>Each transfer goes to the next pixel, though the loop leaves registers and RAM as they were.</summary>
    [Fact]
    public void ALoopThatFillsThePanelIsNotSkipped()
    {
        Gpl162xx batched = Filling();
        Gpl162xx stepped = Filling();

        batched.RunFrame();
        while (stepped.Frames == 0)
        {
            stepped.StepInstruction();
        }

        Assert.Equal(stepped.CreateDiagnosticState(), batched.CreateDiagnosticState());
        Assert.All(batched.Pixels, pixel => Assert.Equal(0xffffffffu, pixel));

        static Gpl162xx Filling()
        {
            const uint Program = 0x1000;
            Gpl162xx chip = Board();
            foreach ((uint address, ushort value) in (ReadOnlySpan<(uint, ushort)>)
                [(0x200000, 0), (0x200000, 7), (0x20fc00, 1), (0x20fc00, 0x33), (0x200000, 0), (0x200000, 0x22)])
            {
                chip.Write(address, value);
            }
            // ds = 0x20; r1 = 0xff; r2 = 0xfc00; fill: ds:[r2] = r1; jmp fill
            uint next = Program;
            foreach (ushort word in (ReadOnlySpan<ushort>)[0xfe20, 0x9309, 0x00ff, 0x950a, 0xfc00, 0xd2e2, 0xee42])
            {
                chip.Write(next++, word);
            }
            chip.Cpu.SetProgramCounter(Program);
            return chip;
        }
    }

    [Fact]
    public void ItCannotShareTheBusWithARom()
    {
        var image = new byte[0x20000];
        image[(2 * 0xfff7) + 1] = 0x90;
        Assert.Throws<InvalidOperationException>(() => new Gpl162xx(image, CartridgeFormat.Rom).ConnectLcd());
    }
}
