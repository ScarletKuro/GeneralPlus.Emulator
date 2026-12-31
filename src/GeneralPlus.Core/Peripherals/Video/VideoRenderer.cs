// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
// BSD terms are retained in THIRD_PARTY_NOTICES.md at the repository root.
using System.Runtime.CompilerServices;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    internal const int PaletteControl = 0x703a;
    internal const ushort WidePalette = 2; // In the palette control.

    // The machine's bus, read directly: a delegate call per graphics word is
    // costly under WebAssembly.
    private readonly MemoryBus? _bus;
    // Without a bus, the whole address space of a machine that keeps it in one array.
    private readonly ushort[] _memory = [];
    private static readonly uint[] Rgb555Colors = CreateRgb555();
    /// <summary>Alpha bits of a rendered frame pixel.</summary>
    private const uint Opaque = 0xff000000;
    // PPU control bit 4, on chips that can show 640x480 pixels.
    private const ushort VgaPicture = 0x0010;
    private uint[] _currentColors = Rgb555Colors;
    private uint[]? _adjustedColors;
    private static readonly ushort[] NoAttributeHigh = new ushort[4];
    private readonly uint[] _verticalLines = new uint[480];
    // Covers the tallest page and stays clear of the value that marks lines without one.
    private const uint MapLineMask = 0xffff;
    private readonly ushort[] _line = new ushort[640];
    private ushort _increment;
    private ushort _compressionStart;
    private ushort _compressionStep;
    private ushort _blendControl;
    private ushort _fade;
    private ushort _spriteControl;
    private ushort _videoControl;
    // Palette control bit 4: every text layer and sprite selects one of the four
    // palettes with two bits of its own, instead of palettes 0/2 for text and
    // 0/2 or 1/3 for sprites.
    private bool _paletteSelection;
    private ushort[]? _widePalette;
    private bool _colorsDirty;
    // Width of the centred sprite coordinate space: the free-size width, or 320.
    private int _spriteCoordinateWidth = 320;
    private int _spriteCoordinateHeight = 256;
    private int _spriteScreenWidth = 320;
    // The per-line tables have an entry for each of 240 lines, or for every two lines in VGA.
    private int _lineEntryShift;

    /// <summary>Mask applied to graphics word addresses.</summary>
    public uint MemoryAddressMask { get; set; } = 0x3fffff;

    /// <summary>Creates a renderer in its reset state that reads tile maps and graphics through <see cref="MemoryBus.ReadDevice"/>.</summary>
    /// <param name="bus">The machine's bus.</param>
    public VideoRenderer(MemoryBus bus)
    {
        ArgumentNullException.ThrowIfNull(bus);
        _bus = bus;
        Reset();
    }

    /// <summary>Creates a renderer in its reset state that reads tile maps and graphics straight from an array.</summary>
    /// <param name="memory">The whole address space; its length is a power of two, at which addresses wrap.</param>
    public VideoRenderer(ushort[] memory)
    {
        FlatMemory.Validate(memory);
        _memory = memory;
        Reset();
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadMemory(uint address)
    {
        return _bus?.ReadDevice(address) ?? FlatMemory.Read(_memory, address);
    }

    /// <summary>The words from an address on, when they lie in one piece of an array and need no bus.</summary>
    private bool TryGetWords(uint address, int count, out ReadOnlySpan<ushort> words)
    {
        words = default;
        address &= MemoryAddressMask;
        if (_memory is null || address + (uint)count - 1 > MemoryAddressMask)
        {
            return false;
        }
        int start = (int)(address & (uint)(_memory.Length - 1));
        if (start + count > _memory.Length)
        {
            return false;
        }
        words = _memory.AsSpan(start, count);
        return true;
    }

    private static uint[] CreateRgb555()
    {
        var colors = new uint[0x8000];
        for (uint color = 0; color < colors.Length; color++)
        {
            uint red = Expand5((color >> 10) & 31);
            uint green = Expand5((color >> 5) & 31);
            uint blue = Expand5(color & 31);
            colors[color] = (red << 16) | (green << 8) | blue;
        }
        return colors;
    }

    /// <summary>
    /// Restores power-on video state: no vertical compression, blending or fade,
    /// and sprites enabled.
    /// </summary>
    public void Reset()
    {
        _increment = 0;
        _compressionStart = 0;
        _compressionStep = 0;
        _blendControl = 0;
        _fade = 0;
        _spriteControl = 1;
        _videoControl = 0;
        Array.Fill(_verticalLines, uint.MaxValue);
        _colorsDirty = true;
    }

    /// <summary>
    /// Sets the vertical compression rate (register 0x701c): source lines advanced
    /// per screen line, in units of 1/32 line, for tile pages with compression enabled.
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetCompressionIncrement(ushort value)
    {
        _increment = value;
        UpdateVerticalLines();
    }

    /// <summary>
    /// Sets the first compressed screen line (register 0x701d); compressed pages draw
    /// nothing above it.
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetCompressionStart(ushort value)
    {
        _compressionStart = value;
        UpdateVerticalLines();
    }

    /// <summary>
    /// Sets the signed adjustment of the compression rate applied on every screen line
    /// (register 0x701e, low byte), in units of 1/1024 line, producing a perspective effect.
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetCompressionStep(ushort value)
    {
        _compressionStep = value;
        UpdateVerticalLines();
    }

    /// <summary>
    /// Sets the blend level for tiles marked as blended (register 0x702a); the low
    /// two bits select 8/32 to 32/32 opacity.
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetBlendControl(ushort value)
    {
        _blendControl = value;
    }

    /// <summary>
    /// Sets the fade amount (register 0x7030) subtracted from every 8-bit output
    /// channel, clamped at black.
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetFade(ushort value)
    {
        if (_fade != value)
        {
            _colorsDirty = true;
        }

        _fade = value;
    }

    /// <summary>
    /// Sets the sprite control register (0x7042): enable, absolute rather than
    /// centered coordinates, extended tile addresses and the sprite count limit
    /// in the high byte (zero meaning all 256).
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetSpriteControl(ushort value)
    {
        _spriteControl = value;
    }

    /// <summary>
    /// Sets the PPU control register (0x707f), which selects free-size graphics
    /// addressing, extended tile and sprite attributes and skipping of tile zero.
    /// </summary>
    /// <param name="value">Register value.</param>
    private void SetVideoControl(ushort value)
    {
        _videoControl = value;
    }

    /// <summary>
    /// Renders a complete frame from the current PPU registers, tile pages and
    /// sprites, drawing the enabled pages and sprites in four priority passes per line.
    /// </summary>
    /// <param name="memory">Internal RAM and register words, including the PPU registers at 0x7000.</param>
    /// <param name="palette">Palette RAM of RGB555 colors; bit 15 marks a transparent entry.</param>
    /// <param name="sprites">Sprite RAM, including the extended attributes at offset 0x400.</param>
    /// <param name="pixels">Destination of opaque ARGB pixels, row by row.</param>
    /// <param name="width">Visible columns, 1 to 640.</param>
    /// <param name="height">Visible scanlines, 1 to 480.</param>
    /// <param name="extendedPages">Enable a fourth tile page, the high attribute registers at 0x70b0–0x70b3 and the high map pointer registers at 0x70b4–0x70bb.</param>
    /// <param name="thirdPageRotation">Cosine and sine of the third tile page, on chips that turn it.</param>
    /// <param name="firstLine">The first line to draw; those above it keep their pixels.</param>
    /// <param name="endLine">The line to stop before, or -1 to draw to the bottom.</param>
    public void Render(ushort[] memory, ushort[] palette, ushort[] sprites, Span<uint> pixels, int width = 128, int height = 128, bool extendedPages = false,
        ReadOnlySpan<ushort> thirdPageRotation = default, int firstLine = 0, int endLine = -1)
    {
        Render(memory, palette, sprites, pixels, default, width, height, extendedPages, thirdPageRotation, firstLine, endLine, lineStep: 1);
    }

    /// <summary>Renders as <see cref="Render(ushort[], ushort[], ushort[], Span{uint}, int, int, bool, ReadOnlySpan{ushort}, int, int)"/> does, but to RGB565 pixels.</summary>
    /// <param name="memory">Internal RAM and register words.</param>
    /// <param name="palette">Palette RAM.</param>
    /// <param name="sprites">Sprite RAM.</param>
    /// <param name="pixels">Destination of RGB565 pixels, row by row.</param>
    /// <param name="width">Visible columns.</param>
    /// <param name="height">Visible scanlines.</param>
    /// <param name="extendedPages">Enable the fourth tile page and the high registers.</param>
    /// <param name="thirdPageRotation">Cosine and sine of the third tile page.</param>
    /// <param name="firstLine">The first line to draw.</param>
    /// <param name="lineStep">2 to draw only the lines of one field, or 1 for all.</param>
    public void RenderRgb565(ushort[] memory, ushort[] palette, ushort[] sprites, Span<ushort> pixels, int width, int height, bool extendedPages,
        ReadOnlySpan<ushort> thirdPageRotation, int firstLine, int lineStep)
    {
        Render(memory, palette, sprites, default, pixels, width, height, extendedPages, thirdPageRotation, firstLine, height, lineStep);
    }

    /// <summary>Whether palette RAM holds 25-bit colours, which only the chip with extended pages has.</summary>
    internal static bool HasWidePalette(ushort[] memory, bool extendedPages) => extendedPages && (memory[PaletteControl] & WidePalette) != 0;

    // In 25-bit mode the second pair of banks supplies red and transparency.
    // Keep the original words for CPU reads and use the renderer's RGB555 precision.
    internal static void DecodeWidePalette(ReadOnlySpan<ushort> palette, Span<ushort> colors)
    {
        for (int i = 0; i < 512; i++)
        {
            int low = palette[i];
            int high = palette[i + 512];
            ushort color = (ushort)(((high & 0x1f8) << 7) | ((low >> 6) & 0x3e0) | ((low >> 3) & 31));
            colors[i] = colors[i + 512] = color;
        }
    }

    // Lines go to the 32-bit pixels or, if there are any, to the RGB565 words.
    private void Render(ushort[] memory, ushort[] palette, ushort[] sprites, Span<uint> pixels, Span<ushort> words, int width, int height, bool extendedPages,
        ReadOnlySpan<ushort> thirdPageRotation, int firstLine, int endLine, int lineStep)
    {
        if (width is < 1 or > 640 || height is < 1 or > 480
            || memory.Length < 0x9000 || palette.Length < 4096 || sprites.Length < 4096 || Math.Max(pixels.Length, words.Length) < width * height)
        {
            throw new ArgumentException("The renderer requires complete memory, video buffers and a supported frame size.");
        }
        if (endLine < 0)
        {
            endLine = height;
        }
        ArgumentOutOfRangeException.ThrowIfNegative(firstLine);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(lineStep);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(endLine, height);
        if (firstLine >= endLine)
        {
            return;
        }

        SetCompressionIncrement(memory[0x701c]);
        SetCompressionStart(memory[0x701d]);
        SetCompressionStep(memory[0x701e]);
        SetBlendControl(memory[0x702a]);
        SetFade(memory[0x7030]);
        SetSpriteControl(memory[0x7042]);
        SetVideoControl(memory[0x707f]);
        if (HasWidePalette(memory, extendedPages))
        {
            _widePalette ??= new ushort[1024];
            DecodeWidePalette(palette, _widePalette);
            palette = _widePalette;
        }
        _paletteSelection = (memory[PaletteControl] & 0x10) != 0;
        bool freeSize = (memory[0x707f] & 0x40) != 0
            && memory[0x70dc] is > 0 and <= 640 && memory[0x70db] is > 0 and <= 512;
        // It changes only the horizontal origin; the vertical one stays 128, including on
        // 128-line LCDs.
        _spriteCoordinateWidth = freeSize ? memory[0x70dc] : 320;
        _spriteCoordinateHeight = 256;
        _spriteScreenWidth = 320;
        _lineEntryShift = 0;
        if ((memory[0x707f] & VgaPicture) != 0 && width == 640 && height == 480)
        {
            _spriteCoordinateWidth = width;
            // Twice the 256 lines of the smaller picture, whose middle is line 128 of 240 too.
            _spriteCoordinateHeight = 512;
            _spriteScreenWidth = width;
            _lineEntryShift = 1;
        }

        uint spriteBase = (memory[0x707f] & 0x40) != 0
            ? ((uint)(memory[0x702d] & 0x7ff) << 16) | memory[0x7022]
            : (uint)memory[0x7022] * 64;
        var clip = new ClipRectangle(0, width - 1, 0, height - 1);
        ReadOnlySpan<ushort> high = extendedPages ? memory.AsSpan(0x70b4, 8) : default;
        ReadOnlySpan<ushort> attributeHigh = extendedPages ? memory.AsSpan(0x70b0, 4) : NoAttributeHigh;

        PrepareFrameSprites(memory[PaletteControl], sprites);
        int firstPriority = PagePriority(memory[0x7012], memory[0x7013]);
        int secondPriority = PagePriority(memory[0x7018], memory[0x7019]);
        int thirdPriority = PagePriority(memory[0x7004], memory[0x7005]);
        int fourthPriority = extendedPages ? PagePriority(memory[0x700c], memory[0x700d]) : -1;
        for (uint y = (uint)firstLine; y < endLine; y += (uint)lineStep)
        {
            BeginLine(clip);
            for (int priority = 0; priority < 4; priority++)
            {
                if (firstPriority == priority)
                {
                    DrawPage(clip, y, memory[0x702b], memory[0x7020],
                        memory.AsSpan(0x7010), memory.AsSpan(0x7012), palette, memory.AsSpan(0x7100), high, attributeHigh[0],
                        memory.AsSpan(0x7200));
                }
                if (secondPriority == priority)
                {
                    DrawPage(clip, y, memory[0x702c], memory[0x7021],
                        memory.AsSpan(0x7016), memory.AsSpan(0x7018), palette, memory.AsSpan(0x7100), extendedPages ? high[2..] : default, attributeHigh[1]);
                }
                if (thirdPriority == priority)
                {
                    DrawPage(clip, y, memory[0x702e], memory[0x7023],
                        memory.AsSpan(0x7000), memory.AsSpan(0x7004), palette, memory.AsSpan(0x7100), extendedPages ? high[4..] : default, attributeHigh[2],
                        rotation: thirdPageRotation);
                }
                if (fourthPriority == priority)
                {
                    DrawPage(clip, y, memory[0x702f], memory[0x7024],
                        memory.AsSpan(0x7008), memory.AsSpan(0x700c), palette, memory.AsSpan(0x7100), high[6..], attributeHigh[3],
                        rotation: memory.AsSpan(0x7028, 2));
                }
                DrawFrameSprites(priority, y, spriteBase, palette);
            }

            if (words.IsEmpty)
            {
                ApplyPalette(pixels.Slice((int)y * width, width), clip);
            }
            else
            {
                ApplyPalette(words.Slice((int)y * width, width), clip);
            }
        }
    }

    /// <summary>
    /// Starts a scanline: applies a pending fade change and clears
    /// the line buffer to black within the clip bounds.
    /// </summary>
    /// <param name="clip">Visible area whose columns are cleared.</param>
    private void BeginLine(ClipRectangle clip)
    {
        UpdateColors();
        _line.AsSpan(clip.MinX, clip.MaxX - clip.MinX + 1).Clear();
    }

    /// <summary>Converts the composed scanline to opaque pixels with the fade applied.</summary>
    private void ApplyPalette(Span<uint> row, ClipRectangle clip)
    {
        ReadOnlySpan<ushort> line = _line.AsSpan(clip.MinX, row.Length);
        uint[] colors = _currentColors;
        for (int x = 0; x < line.Length; x++)
        {
            // The line never holds a transparent colour.
            row[x] = colors[line[x]] | Opaque;
        }
    }

    /// <summary>Converts the composed scanline to RGB565 with the fade applied.</summary>
    private void ApplyPalette(Span<ushort> row, ClipRectangle clip)
    {
        ReadOnlySpan<ushort> line = _line.AsSpan(clip.MinX, row.Length);
        uint[] colors = _currentColors;
        if (colors == Rgb555Colors)
        {
            Rgb555.ToRgb565(line, row);
            return;
        }
        for (int x = 0; x < line.Length; x++)
        {
            row[x] = Rgb565.Pack(colors[line[x]]);
        }
    }

    /// <summary>
    /// The map line of every screen line under vertical compression. From the start line on,
    /// the position moves by the rate, in 1/32 map lines, and the rate by the step, in 1/32
    /// of that, once per screen line; fractions of the rate are cut off.
    /// </summary>
    /// <remarks>
    /// Measured from the SPG290 programming guide (9.9.1): it reproduces every edge in its
    /// pictures of rate 0 with step +9 and of rate 0x42 with step -9.
    /// </remarks>
    private void UpdateVerticalLines()
    {
        int step = (sbyte)_compressionStep;
        int rate = _increment << 5;
        int position = 0;
        for (int i = 0; i < _verticalLines.Length; i++)
        {
            if (i < _compressionStart)
            {
                _verticalLines[i] = uint.MaxValue;
                continue;
            }
            // Pages wrap this to their own height, which is 512 lines on a double-height page.
            _verticalLines[i] = (uint)(position >> 5) & MapLineMask;
            position += rate >> 5;
            rate += step;
        }
    }

    private void UpdateColors()
    {
        if (!_colorsDirty)
        {
            return;
        }

        // The unadjusted table is immutable and shared by every renderer.
        // Allocate a private table only when this instance fades.
        if (_fade == 0)
        {
            _currentColors = Rgb555Colors;
            _colorsDirty = false;
            return;
        }
        _currentColors = _adjustedColors ??= new uint[Rgb555Colors.Length];

        for (int i = 0; i < Rgb555Colors.Length; i++)
        {
            uint source = Rgb555Colors[i];
            byte red = (byte)(source >> 16);
            byte green = (byte)(source >> 8);
            byte blue = (byte)source;
            byte r = unchecked((byte)(red - _fade));
            byte g = unchecked((byte)(green - _fade));
            byte b = unchecked((byte)(blue - _fade));
            _currentColors[i] = (r > red ? 0u : (uint)r << 16)
                | (g > green ? 0u : (uint)g << 8)
                | (b > blue ? 0u : b);
        }

        _colorsDirty = false;
    }

    private static uint Expand5(uint value)
    {
        return (value << 3) | (value >> 2);
    }

    private static byte Mix(int bottom, int top, int alpha)
    {
        return (byte)((((32 - alpha) * bottom) + (alpha * top)) >> 5);
    }
}
