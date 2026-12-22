// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
// BSD terms are retained in THIRD_PARTY_NOTICES.md at the repository root.
using System.Runtime.CompilerServices;
using GeneralPlus.Core.Chips.Gpl951;
using GeneralPlus.Core.Machine;

namespace GeneralPlus.Core.Peripherals.Video;

public sealed partial class VideoRenderer
{
    private readonly Func<uint, ushort> _read;
    // The machine's bus, read directly: a delegate call per graphics word is
    // costly under WebAssembly.
    private readonly MemoryBus? _bus;
    // Or the whole address space, on a machine that keeps it in one array.
    private readonly ushort[]? _memory;
    private static readonly uint[] Rgb555 = CreateRgb555();
    private uint[] _currentColors = Rgb555;
    private uint[]? _adjustedColors;
    private static readonly ushort[] NoAttributeHigh = new ushort[4];
    private readonly uint[] _verticalLines = new uint[480];
    private readonly ushort[] _line = new ushort[640];
    private ushort _increment;
    private ushort _compressionStart;
    private ushort _compressionStep;
    private ushort _blendControl;
    private ushort _fade;
    private ushort _saturation;
    private ushort _spriteControl;
    private ushort _videoControl;
    // Palette control bit 4: every text layer and sprite selects one of the four
    // palettes with two bits of its own, instead of palettes 0/2 for text and
    // 0/2 or 1/3 for sprites.
    private bool _paletteSelection;
    private bool _colorsDirty;

    /// <summary>Reads graphics words below <see cref="ChipSelectBase"/> when drawing from chip-select space.</summary>
    public Func<uint, ushort> ReadCpu { get; set; }

    /// <summary>
    /// Reads graphics words at or above <see cref="ChipSelectBase"/> when drawing from chip-select
    /// space; receives the offset relative to that base.
    /// </summary>
    public Func<uint, ushort> ReadChipSelect { get; set; }

    /// <summary>Word address where chip-select graphics reads switch from the CPU bus to the chip-select device.</summary>
    public uint ChipSelectBase { get; set; }

    /// <summary>Mask applied to graphics word addresses read through the CPU bus outside chip-select mode.</summary>
    public uint MemoryAddressMask { get; set; } = 0x3fffff;

    /// <summary>
    /// Width of the centered sprite coordinate space, or zero to use the screen width;
    /// <see cref="Render"/> sets it from the free-size width register.
    /// </summary>
    public int SpriteCoordinateWidth { get; set; }

    /// <summary>Height of the centered sprite coordinate space, or zero to use the screen height.</summary>
    public int SpriteCoordinateHeight { get; set; }

    /// <summary>Creates a renderer in its reset state.</summary>
    /// <param name="read">
    /// Reads a word from the CPU bus for tile maps and graphics; also the initial
    /// <see cref="ReadCpu"/> and <see cref="ReadChipSelect"/>.
    /// </param>
    public VideoRenderer(Func<uint, ushort> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
        ReadCpu = read;
        ReadChipSelect = read;
        Reset();
    }

    /// <summary>Creates a renderer in its reset state that reads tile maps and graphics through <see cref="MemoryBus.ReadDevice"/>.</summary>
    /// <param name="bus">The machine's bus; its device reads are also the initial <see cref="ReadCpu"/> and <see cref="ReadChipSelect"/>.</param>
    public VideoRenderer(MemoryBus bus)
        : this((bus ?? throw new ArgumentNullException(nameof(bus))).ReadDevice)
    {
        _bus = bus;
    }

    /// <summary>Creates a renderer in its reset state that reads tile maps and graphics straight from an array.</summary>
    /// <param name="memory">The whole address space; its length is a power of two, at which addresses wrap.</param>
    public VideoRenderer(ushort[] memory)
        : this(FlatMemory.Reader(memory))
    {
        _memory = memory;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private ushort ReadMemory(uint address)
    {
        if (_bus is not null)
        {
            return _bus.ReadDevice(address);
        }
        return _memory is not null ? FlatMemory.Read(_memory, address) : _read(address);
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
    /// neutral saturation and sprites enabled.
    /// </summary>
    public void Reset()
    {
        _increment = 0;
        _compressionStart = 0;
        _compressionStep = 0;
        _blendControl = 0;
        _fade = 0;
        _saturation = 0x20;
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
    public void SetCompressionIncrement(ushort value)
    {
        _increment = value;
        UpdateVerticalLines();
    }

    /// <summary>
    /// Sets the first compressed screen line (register 0x701d); compressed pages draw
    /// nothing above it.
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetCompressionStart(ushort value)
    {
        _compressionStart = value;
        UpdateVerticalLines();
    }

    /// <summary>
    /// Sets the signed adjustment of the compression rate applied as each source
    /// line is consumed (register 0x701e, low byte), producing a perspective effect.
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetCompressionStep(ushort value)
    {
        _compressionStep = value;
        UpdateVerticalLines();
    }

    /// <summary>
    /// Sets the blend level for tiles marked as blended (register 0x702a); the low
    /// two bits select 8/32 to 32/32 opacity.
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetBlendControl(ushort value)
    {
        _blendControl = value;
    }

    /// <summary>
    /// Sets the fade amount (register 0x7030) subtracted from every 8-bit output
    /// channel, clamped at black.
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetFade(ushort value)
    {
        if (_fade != value)
        {
            _colorsDirty = true;
        }

        _fade = value;
    }

    /// <summary>
    /// Sets the output color saturation; a low byte of 0x20 is neutral, larger
    /// values desaturate toward grayscale at 0xff and smaller values oversaturate.
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetSaturation(ushort value)
    {
        if (_saturation != value)
        {
            _colorsDirty = true;
        }

        _saturation = value;
    }

    /// <summary>
    /// Sets the sprite control register (0x7042): enable, absolute rather than
    /// centered coordinates, extended tile addresses and the sprite count limit
    /// in the high byte (zero meaning all 256).
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetSpriteControl(ushort value)
    {
        _spriteControl = value;
    }

    /// <summary>
    /// Sets the PPU control register (0x707f), which selects free-size graphics
    /// addressing, extended tile and sprite attributes and skipping of tile zero.
    /// </summary>
    /// <param name="value">Register value.</param>
    public void SetVideoControl(ushort value)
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
    public void Render(ushort[] memory, ushort[] palette, ushort[] sprites, Span<uint> pixels, int width = 128, int height = 128, bool extendedPages = false)
    {
        if (width is < 1 or > 640 || height is < 1 or > 480
            || memory.Length < 0x9000 || palette.Length < 4096 || sprites.Length < 4096 || pixels.Length < width * height)
        {
            throw new ArgumentException("The renderer requires complete memory, video buffers and a supported frame size.");
        }

        SetCompressionIncrement(memory[0x701c]);
        SetCompressionStart(memory[0x701d]);
        SetCompressionStep(memory[0x701e]);
        SetBlendControl(memory[0x702a]);
        SetFade(memory[0x7030]);
        SetSpriteControl(memory[0x7042]);
        SetVideoControl(memory[0x707f]);
        _paletteSelection = (memory[0x703a] & 0x10) != 0;
        bool freeSize = (memory[0x707f] & 0x40) != 0
            && memory[0x70dc] is > 0 and <= 640 && memory[0x70db] is > 0 and <= 512;
        SpriteCoordinateWidth = freeSize ? memory[0x70dc] : 0;
        // FREE width changes the horizontal origin. The vertical coordinate
        // origin remains 128 in low-resolution mode, including 128-line LCDs.
        SpriteCoordinateHeight = 0;

        uint spriteBase = (memory[0x707f] & 0x40) != 0
            ? ((uint)(memory[0x702d] & 0x7ff) << 16) | memory[0x7022]
            : (uint)memory[0x7022] * 64;
        var clip = new ClipRectangle(0, width - 1, 0, height - 1);
        ReadOnlySpan<ushort> high = extendedPages ? memory.AsSpan(0x70b4, 8) : default;
        ReadOnlySpan<ushort> attributeHigh = extendedPages ? memory.AsSpan(0x70b0, 4) : NoAttributeHigh;

        PrepareFrameSprites(1, memory[0x703a], false, sprites);
        for (uint y = 0; y < height; y++)
        {
            BeginLine(clip);
            for (int priority = 0; priority < 4; priority++)
            {
                DrawPage(false, clip, y, priority, memory[0x702b], memory[0x7020],
                    memory.AsSpan(0x7010), memory.AsSpan(0x7012), palette, memory.AsSpan(0x7100), high, attributeHigh[0]);
                DrawPage(false, clip, y, priority, memory[0x702c], memory[0x7021],
                    memory.AsSpan(0x7016), memory.AsSpan(0x7018), palette, memory.AsSpan(0x7100), extendedPages ? high[2..] : default, attributeHigh[1]);
                DrawPage(false, clip, y, priority, memory[0x702e], memory[0x7023],
                    memory.AsSpan(0x7000), memory.AsSpan(0x7004), palette, memory.AsSpan(0x7100), extendedPages ? high[4..] : default, attributeHigh[2]);
                if (extendedPages)
                {
                    DrawPage(false, clip, y, priority, memory[0x702f], memory[0x7024],
                        memory.AsSpan(0x7008), memory.AsSpan(0x700c), palette, memory.AsSpan(0x7100), high[6..], attributeHigh[3]);
                }
                DrawFrameSprites(priority, false, y, spriteBase, palette);
            }

            ApplyPalette(pixels.Slice((int)y * width, width), clip, Opaque);
        }
    }

    /// <summary>
    /// Starts a scanline: applies pending fade and saturation changes and clears
    /// the line buffer to black within the clip bounds.
    /// </summary>
    /// <param name="clip">Visible area whose columns are cleared.</param>
    public void BeginLine(ClipRectangle clip)
    {
        UpdateColors();
        for (int x = clip.MinX; x <= clip.MaxX; x++)
        {
            _line[x] = 0;
        }
    }

    /// <summary>
    /// Converts the composed scanline to RGB pixels with fade and saturation applied;
    /// the alpha byte is left zero.
    /// </summary>
    /// <param name="row">Destination starting at the clip's first column.</param>
    /// <param name="clip">Visible area whose columns are converted.</param>
    public void ApplyPalette(Span<uint> row, ClipRectangle clip)
    {
        ApplyPalette(row, clip, 0);
    }

    /// <summary>Alpha bits of a rendered frame pixel.</summary>
    private const uint Opaque = 0xff000000;

    private void ApplyPalette(Span<uint> row, ClipRectangle clip, uint alpha)
    {
        int destination = 0;
        for (int x = clip.MinX; x <= clip.MaxX; x++)
        {
            ushort color = (_line[x] & 0x8000) != 0 ? (ushort)0 : _line[x];
            row[destination++] = _currentColors[color] | alpha;
        }
    }

    /// <summary>
    /// Converts RGB555 colors to RGB pixels with the current fade and saturation;
    /// colors with bit 15 set become black.
    /// </summary>
    /// <param name="colors">Source RGB555 colors.</param>
    /// <param name="pixels">Destination, at least as long as <paramref name="colors"/>.</param>
    public void ConvertColors(ReadOnlySpan<ushort> colors, Span<uint> pixels)
    {
        if (pixels.Length < colors.Length)
        {
            throw new ArgumentException("The destination must hold every converted color.", nameof(pixels));
        }

        UpdateColors();
        for (int i = 0; i < colors.Length; i++)
        {
            ushort color = (colors[i] & 0x8000) != 0 ? (ushort)0 : colors[i];
            pixels[i] = _currentColors[color];
        }
    }

    private void UpdateVerticalLines()
    {
        int currentLine = 0;
        int step = _compressionStep & 255;
        if ((step & 128) != 0)
        {
            step -= 256;
        }

        int increment = _increment << 4;
        int counter = 0;
        for (int i = 0; i < _verticalLines.Length; i++)
        {
            if (i < _compressionStart)
            {
                _verticalLines[i] = uint.MaxValue;
                continue;
            }
            // Every screen line maps to a map line; pages wrap it to their own map
            // height, which is 512 lines on a double-height page. (Stopping at 255
            // left later lines with entries from an earlier setting.)
            _verticalLines[i] = (uint)currentLine;
            counter += increment;
            while (counter >= 0x200)
            {
                currentLine++;
                increment += step;
                counter -= 0x200;
            }
        }
    }

    private void UpdateColors()
    {
        if (!_colorsDirty)
        {
            return;
        }

        // The unadjusted table is immutable and shared by every renderer.
        // Allocate a private table only when this instance needs color effects.
        if (_fade == 0 && (_saturation & 255) == 0x20)
        {
            _currentColors = Rgb555;
            _colorsDirty = false;
            return;
        }
        _currentColors = _adjustedColors ??= new uint[Rgb555.Length];

        const float toFloat = 1.0f / 255.0f;
        float saturation = (255 - (_saturation & 255)) / 223.0f;
        for (int i = 0; i < Rgb555.Length; i++)
        {
            uint source = Rgb555[i];
            if ((_saturation & 255) != 0x20)
            {
                float red = (byte)(source >> 16) * toFloat;
                float green = (byte)(source >> 8) * toFloat;
                float blue = (byte)source * toFloat;
                float luma = red * 0.299f + green * 0.587f + blue * 0.114f;
                int r = (int)MathF.Floor((luma + (red - luma) * saturation) * 255.0f);
                int g = (int)MathF.Floor((luma + (green - luma) * saturation) * 255.0f);
                int b = (int)MathF.Floor((luma + (blue - luma) * saturation) * 255.0f);
                source = ((uint)Math.Clamp(r, 0, 255) << 16)
                    | ((uint)Math.Clamp(g, 0, 255) << 8)
                    | (uint)Math.Clamp(b, 0, 255);
            }

            if (_fade != 0)
            {
                byte red = (byte)(source >> 16);
                byte green = (byte)(source >> 8);
                byte blue = (byte)source;
                byte r = unchecked((byte)(red - _fade));
                byte g = unchecked((byte)(green - _fade));
                byte b = unchecked((byte)(blue - _fade));
                source = (r > red ? 0u : (uint)r << 16)
                    | (g > green ? 0u : (uint)g << 8)
                    | (b > blue ? 0u : b);
            }

            _currentColors[i] = source;
        }

        _colorsDirty = false;
    }

    private static uint Expand5(uint value)
    {
        return (value << 3) | (value >> 2);
    }

    private static byte Mix(int bottom, int top, int alpha)
    {
        return (byte)(((32 - alpha) * bottom + alpha * top) >> 5);
    }
}
