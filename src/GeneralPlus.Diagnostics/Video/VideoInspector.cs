// SPDX-License-Identifier: GPL-2.0-or-later
using System.Numerics;
using GeneralPlus.Core.Chips.Gpl162;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Diagnostics.Video;

/// <summary>
/// Takes the picture of a stopped machine apart. It draws changed copies of the PPU's state with
/// the machine's own renderer, so it shows what the renderer does and costs a running game nothing.
/// </summary>
public sealed class VideoInspector
{
    private const int Fade = 0x7030;
    private const int BlendLevel = 0x702a;
    private const int SpriteControl = 0x7042;
    private const int VideoControl = 0x707f;
    private const uint Black = 0xff000000;
    private const uint Uncovered = 0xffff00ff;

    private readonly IMachine _machine;
    private readonly VideoState _state;
    private readonly ushort[] _colors;

    /// <summary>Copies the display state of a machine as it is now.</summary>
    /// <exception cref="NotSupportedException">The machine's picture does not come from its PPU.</exception>
    public VideoInspector(IMachine machine)
    {
        _machine = machine;
        _state = machine switch
        {
            Gpl951xx chip => chip.CaptureVideo(),
            Gpl162xx chip => chip.CaptureVideo(),
            _ => throw new NotSupportedException("Diagnostics do not support this machine.")
        };
        _colors = _state.Colors();
        Pages = _state.DescribePages();
        Sprites = _state.DescribeSprites();
    }

    /// <summary>The background pages, also those not enabled.</summary>
    public VideoPage[] Pages { get; }

    /// <summary>The sprites the PPU draws, also those outside the screen.</summary>
    public VideoSprite[] Sprites { get; }

    /// <summary>The PPU's registers and memories, a copy.</summary>
    public VideoState State => _state;

    /// <summary>The picture the registers describe now, as shown.</summary>
    public uint[] Picture()
    {
        return Turn(Draw(_state));
    }

    /// <summary>A page alone, as shown, unblended and unfaded; magenta where it has no pixel.</summary>
    public uint[] PagePicture(VideoPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        VideoState alone = Unmixed(OnlyPage(page));
        return Turn(HoldsColors(page) ? MarkTransparent(alone, page) : MarkUncovered(alone));
    }

    /// <summary>All sprites without the pages, as shown, unblended and unfaded; magenta where there is none.</summary>
    public uint[] SpritePicture()
    {
        return Turn(MarkUncovered(Unmixed(OnlySprites())));
    }

    /// <summary>How many pixels of the screen each sprite of <see cref="Sprites"/> has, also where another one covers it.</summary>
    public int[] SpriteCoverage()
    {
        VideoState probe = Probe(OnlySprites());
        return [.. Sprites.Select(sprite =>
        {
            ShowOneSprite(probe, sprite.Index);
            return Draw(probe).Count(pixel => pixel != Black);
        })];
    }

    /// <summary>Everything that has a pixel at a place of the picture as shown.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The place is outside the picture.</exception>
    public VideoPixel Pixel(int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(x);
        ArgumentOutOfRangeException.ThrowIfNegative(y);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(x, _machine.PixelWidth);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(y, _machine.PixelHeight);
        (int column, int line) = ToPanel(x, y);
        VideoState sprites = Probe(OnlySprites());
        var sources = new List<VideoSource>();
        bool covered = false;
        for (int priority = 3; priority >= 0; priority--)
        {
            foreach (VideoSprite sprite in Sprites.Where(sprite => sprite.Priority == priority).Reverse())
            {
                ShowOneSprite(sprites, sprite.Index);
                if (PaletteIndex(sprites, column, line) is int index)
                {
                    sources.Add(new VideoSource(null, null, sprite, index, _colors[index], sprite.Blend, !covered));
                    covered |= !sprite.Blend;
                }
            }
            foreach (VideoPage page in Pages.Where(page => page.Enabled && page.Priority == priority).Reverse())
            {
                if (PageSource(page, column, line, !covered) is { } source)
                {
                    sources.Add(source);
                    covered |= !source.Blend;
                }
            }
        }
        return new VideoPixel(x, y, _machine.Pixels[(y * _machine.PixelWidth) + x], DrawPixel(_state, column, line), [.. sources]);
    }

    private VideoSource? PageSource(VideoPage page, int column, int line, bool visible)
    {
        VideoState probe = Probe(OnlyPage(page));
        if (page.Bitmap)
        {
            bool blend = (page.Control & 0x100) != 0;
            if (HoldsColors(page))
            {
                // Such a pixel names no palette entry.
                return IsTransparent(DrawPixel(TransparencyProbe(probe, page), column, line)) ? null : new VideoSource(page, null, null, null, Rgb555(DrawPixel(probe, column, line)), blend, visible);
            }
            return PaletteIndex(probe, column, line) is int entry
                ? new VideoSource(page, null, null, entry, _colors[entry], blend, visible) : null;
        }
        if (PaletteIndex(probe, column, line) is not int index)
        {
            return null;
        }
        VideoTile tile = _state.DescribeTile(page, FindCell(page, column, line));
        return new VideoSource(page, tile, null, index, _colors[index], tile.Blend, visible);
    }

    /// <summary>
    /// The map entry a page shows at a pixel, whatever scrolls, compresses or turns it. The page is
    /// drawn with a map of two plain tiles, once for each bit of an entry's place: the tile seen is the bit.
    /// </summary>
    private int FindCell(VideoPage page, int column, int line)
    {
        const int Graphics = 0x10000;
        var memory = new ushort[0x40000];
        // Tile 1 selects entry 0 in every pixel, tile 2 the last one.
        Array.Fill(memory, ushort.MaxValue, Graphics + (2 * page.BitsPerPixel * page.TileWidth / 16 * page.TileHeight),
            page.BitsPerPixel * page.TileWidth / 16 * page.TileHeight);
        VideoState probe = OnlyPage(page).Copy(memory);
        ushort[] registers = probe.Registers;
        registers[Fade] = 0;
        bool freeSize = (registers[VideoControl] & 0x40) != 0;
        // No extended tile numbers, and tile attributes and colour from the page.
        registers[VideoControl] &= unchecked((ushort)~6);
        registers[page.AttributeRegister] &= unchecked((ushort)~0x0f00);
        registers[page.AttributeRegister + 1] = (ushort)((page.Control & ~0x0304) | 2);
        registers[page.AttributeRegister + 2] = 0;
        if (page.MapHighRegister != 0)
        {
            registers[page.MapHighRegister] = 0;
        }
        registers[page.SegmentHighRegister] = freeSize ? (ushort)(Graphics >> 16) : (ushort)0;
        registers[page.SegmentLowRegister] = freeSize ? (ushort)0 : (ushort)(Graphics / 64);
        var colors = new ushort[probe.Palette.Length];
        Array.Fill(colors, (ushort)1);
        Array.Fill(colors, (ushort)2, 1, 255);
        probe.SetColors(colors);

        int cell = 0;
        for (int bit = 0; bit < BitOperations.Log2((uint)page.Cells); bit++)
        {
            for (int entry = 0; entry < page.Cells; entry++)
            {
                memory[entry] = (ushort)(1 + ((entry >> bit) & 1));
            }
            if (Rgb555(DrawPixel(probe, column, line)) == 2)
            {
                cell |= 1 << bit;
            }
        }
        return cell;
    }

    private VideoState OnlyPage(VideoPage shown)
    {
        VideoState state = _state.Copy();
        state.Registers[SpriteControl] &= 0xfffe;
        foreach (VideoPage page in Pages.Where(page => page.Number != shown.Number))
        {
            state.Registers[page.AttributeRegister + 1] &= unchecked((ushort)~8);
        }
        return state;
    }

    private VideoState OnlySprites()
    {
        VideoState state = _state.Copy();
        foreach (VideoPage page in Pages)
        {
            state.Registers[page.AttributeRegister + 1] &= unchecked((ushort)~8);
        }
        return state;
    }

    // A sprite with tile 0 is not drawn.
    private void ShowOneSprite(VideoState state, int index)
    {
        for (int sprite = 0; sprite < 256; sprite++)
        {
            state.Sprites[sprite * 4] = sprite == index ? _state.Sprites[sprite * 4] : (ushort)0;
        }
    }

    // Blended pixels at full strength, and no fade.
    private VideoState Unmixed(VideoState state)
    {
        state.Registers[Fade] = 0;
        state.Registers[BlendLevel] = 3;
        state.Registers[SpriteControl] &= unchecked((ushort)~4);
        foreach (VideoPage page in Pages)
        {
            state.Registers[page.AttributeRegister + 1] &= unchecked((ushort)~0x200);
        }
        return state;
    }

    /// <summary>Makes every colour name its palette entry: one more than its number, so that black means no pixel.</summary>
    private VideoState Probe(VideoState state)
    {
        Unmixed(state);
        ushort[] colors = state.Colors();
        for (int index = 0; index < colors.Length; index++)
        {
            colors[index] = (ushort)((colors[index] & 0x8000) | (index + 1));
        }
        state.SetColors(colors);
        return state;
    }

    private uint[] MarkUncovered(VideoState state)
    {
        uint[] picture = Draw(state);
        uint[] probe = Draw(Probe(state));
        for (int i = 0; i < picture.Length; i++)
        {
            if (probe[i] == Black)
            {
                picture[i] = Uncovered;
            }
        }
        return picture;
    }

    private static uint[] MarkTransparent(VideoState state, VideoPage page)
    {
        uint[] picture = Draw(state);
        uint[] probe = Draw(TransparencyProbe(state, page));
        for (int i = 0; i < picture.Length; i++)
        {
            if (IsTransparent(probe[i]))
            {
                picture[i] = Uncovered;
            }
        }
        return picture;
    }

    /// <summary>Whether a page is a bitmap of colours instead of palette entries. It covers the whole screen.</summary>
    private static bool HoldsColors(VideoPage page) => page.Bitmap && page.BitsPerPixel == 16;

    /// <summary>
    /// Shows which pixels of a bitmap of colours are transparent, for <see cref="IsTransparent"/>. Read as
    /// RGB565, which has no transparency, the bit that marks an RGB555 pixel becomes the top bit of red.
    /// </summary>
    private static VideoState TransparencyProbe(VideoState state, VideoPage page)
    {
        VideoState probe = state.Copy();
        ref ushort attributes = ref probe.Registers[page.AttributeRegister];
        if ((attributes & 3) == 1)
        {
            // Already RGB565: nothing is transparent.
            probe.Registers[page.AttributeRegister + 1] &= unchecked((ushort)~8);
        }
        attributes = (ushort)((attributes & ~3) | 1);
        return probe;
    }

    private static bool IsTransparent(uint probed) => (Rgb555(probed) & 0x4000) != 0;

    private static int? PaletteIndex(VideoState probe, int column, int line)
    {
        int color = Rgb555(DrawPixel(probe, column, line));
        return color == 0 ? null : color - 1;
    }

    private static uint[] Draw(VideoState state)
    {
        var pixels = new uint[state.Width * state.Height];
        state.Render(pixels);
        return pixels;
    }

    private static uint DrawPixel(VideoState state, int column, int line)
    {
        var pixels = new uint[state.Width * state.Height];
        state.Render(pixels, line, line + 1);
        return pixels[(line * state.Width) + column];
    }

    private static ushort Rgb555(uint pixel)
    {
        return (ushort)(((pixel >> 9) & 0x7c00) | ((pixel >> 6) & 0x03e0) | ((pixel >> 3) & 0x001f));
    }

    private int Rotation => _machine is Gpl951xx chip ? chip.DisplayRotation : 0;

    /// <summary>The place in the PPU's picture that a board which mounts its panel turned shows at a place.</summary>
    private (int Column, int Line) ToPanel(int x, int y)
    {
        return Rotation switch
        {
            90 => (y, _state.Height - 1 - x),
            180 => (_state.Width - 1 - x, _state.Height - 1 - y),
            270 => (_state.Width - 1 - y, x),
            _ => (x, y)
        };
    }

    private uint[] Turn(uint[] panel)
    {
        if (Rotation == 0)
        {
            return panel;
        }
        var shown = new uint[panel.Length];
        for (int y = 0; y < _machine.PixelHeight; y++)
        {
            for (int x = 0; x < _machine.PixelWidth; x++)
            {
                (int column, int line) = ToPanel(x, y);
                shown[(y * _machine.PixelWidth) + x] = panel[(line * _state.Width) + column];
            }
        }
        return shown;
    }
}
