// SPDX-License-Identifier: BSD-3-Clause
// Managed adaptation of src/renderer.cpp. Copyright David Haywood, Ryan Holtz.
// BSD terms are retained in THIRD_PARTY_NOTICES.md at the repository root.
namespace GeneralPlus.Core.Video;

public sealed partial class VideoRenderer
{
    private readonly Func<uint, ushort> _read;
    private static readonly uint[] Rgb555 = CreateRgb555();
    private uint[] _currentColors = Rgb555;
    private uint[]? _adjustedColors;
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
    private bool _colorsDirty;

    public Func<uint, ushort> ReadCpu { get; set; }
    public Func<uint, ushort> ReadChipSelect { get; set; }
    public uint ChipSelectBase { get; set; }
    public uint MemoryAddressMask { get; set; } = 0x3fffff;
    public int SpriteCoordinateWidth { get; set; }
    public int SpriteCoordinateHeight { get; set; }

    public VideoRenderer(Func<uint, ushort> read)
    {
        ArgumentNullException.ThrowIfNull(read);
        _read = read;
        ReadCpu = read;
        ReadChipSelect = read;
        Reset();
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

    public void SetCompressionIncrement(ushort value)
    {
        _increment = value;
        UpdateVerticalLines();
    }

    public void SetCompressionStart(ushort value)
    {
        _compressionStart = value;
        UpdateVerticalLines();
    }

    public void SetCompressionStep(ushort value)
    {
        _compressionStep = value;
        UpdateVerticalLines();
    }

    public void SetBlendControl(ushort value)
    {
        _blendControl = value;
    }

    public void SetFade(ushort value)
    {
        if (_fade != value)
        {
            _colorsDirty = true;
        }

        _fade = value;
    }

    public void SetSaturation(ushort value)
    {
        if (_saturation != value)
        {
            _colorsDirty = true;
        }

        _saturation = value;
    }

    public void SetSpriteControl(ushort value)
    {
        _spriteControl = value;
    }

    public void SetVideoControl(ushort value)
    {
        _videoControl = value;
    }

    public void Render(ushort[] memory, ushort[] palette, ushort[] sprites, Span<uint> pixels, int width = 128, int height = 128)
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
        PrepareFrameSprites(1, memory[0x703a], false, sprites);
        for (uint y = 0; y < height; y++)
        {
            BeginLine(clip);
            for (int priority = 0; priority < 4; priority++)
            {
                DrawPage(false, clip, y, priority, memory[0x702b], memory[0x7020],
                    memory.AsSpan(0x7010), memory.AsSpan(0x7012), palette, memory.AsSpan(0x7100));
                DrawPage(false, clip, y, priority, memory[0x702c], memory[0x7021],
                    memory.AsSpan(0x7016), memory.AsSpan(0x7018), palette, memory.AsSpan(0x7100));
                DrawPage(false, clip, y, priority, memory[0x702e], memory[0x7023],
                    memory.AsSpan(0x7000), memory.AsSpan(0x7004), palette, memory.AsSpan(0x7100));
                DrawFrameSprites(priority, false, y, spriteBase, palette);
            }

            ApplyPalette(pixels.Slice((int)y * width, width), clip, Opaque);
        }
    }

    public void BeginLine(ClipRectangle clip)
    {
        UpdateColors();
        for (int x = clip.MinX; x <= clip.MaxX; x++)
        {
            _line[x] = 0;
        }
    }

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
            if (currentLine >= 0 && currentLine < 256)
            {
                _verticalLines[i] = (uint)currentLine;
            }

            // The reference retains the previous entry when currentLine exceeds 255.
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
