// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>
/// A copy of what a machine's PPU draws from, for diagnostics: changing it changes what
/// <see cref="Render"/> draws, not the machine. Tile maps and graphics are read from the
/// machine's own memory.
/// </summary>
public sealed class VideoState
{
    private readonly Func<VideoRenderer> _createRenderer;
    private readonly VideoRenderer _renderer;
    private readonly ushort[] _thirdPageRotation;

    internal VideoState(Func<VideoRenderer> createRenderer, ushort[] registers, ushort[] palette, ushort[] sprites,
        int width, int height, bool extendedPages, ushort[] thirdPageRotation)
    {
        _createRenderer = createRenderer;
        _renderer = createRenderer();
        Registers = registers;
        Palette = palette;
        Sprites = sprites;
        Width = width;
        Height = height;
        ExtendedPages = extendedPages;
        _thirdPageRotation = thirdPageRotation;
    }

    /// <summary>The first 64K words of the address space, with the PPU registers at 0x7000.</summary>
    public ushort[] Registers { get; }

    /// <summary>Palette RAM as the program wrote it; <see cref="Colors"/> has its colours.</summary>
    public ushort[] Palette { get; }

    /// <summary>Sprite RAM.</summary>
    public ushort[] Sprites { get; }

    /// <summary>Columns the PPU draws, before the board turns the picture.</summary>
    public int Width { get; }

    /// <summary>Lines the PPU draws, before the board turns the picture.</summary>
    public int Height { get; }

    /// <summary>Whether the chip has the fourth page and the high page registers.</summary>
    public bool ExtendedPages { get; }

    /// <summary>The colours of the palette's entries: RGB555, transparent with bit 15 set.</summary>
    public ushort[] Colors()
    {
        ushort[] colors = [.. Palette];
        if (VideoRenderer.HasWidePalette(Registers, ExtendedPages))
        {
            VideoRenderer.DecodeWidePalette(Palette, colors);
        }
        return colors;
    }

    /// <summary>Replaces the palette by colours as <see cref="Colors"/> gives them, whatever format the program chose.</summary>
    public void SetColors(ReadOnlySpan<ushort> colors)
    {
        colors.CopyTo(Palette);
        if (ExtendedPages)
        {
            Registers[VideoRenderer.PaletteControl] &= unchecked((ushort)~VideoRenderer.WidePalette);
        }
    }

    /// <summary>A copy to change separately.</summary>
    public VideoState Copy() => Copy(_createRenderer);

    /// <summary>A copy that reads tile maps and graphics from <paramref name="memory"/>.</summary>
    /// <param name="memory">Words, as many as a power of two, at which addresses wrap.</param>
    public VideoState Copy(ushort[] memory) => Copy(() => new VideoRenderer(memory));

    private VideoState Copy(Func<VideoRenderer> createRenderer) => new(createRenderer, [.. Registers], [.. Palette], [.. Sprites],
        Width, Height, ExtendedPages, _thirdPageRotation);

    /// <summary>Draws the picture, or some of its lines, as the machine would.</summary>
    /// <param name="pixels">Opaque ARGB pixels of the whole picture.</param>
    /// <param name="firstLine">The first line to draw.</param>
    /// <param name="endLine">The line to stop before, or -1 to draw to the bottom.</param>
    public void Render(Span<uint> pixels, int firstLine = 0, int endLine = -1)
    {
        _renderer.Render(Registers, Palette, Sprites, pixels, Width, Height, ExtendedPages, _thirdPageRotation, firstLine, endLine);
    }

    /// <summary>The chip's background pages, also those not enabled.</summary>
    public VideoPage[] DescribePages() => _renderer.DescribePages(Registers, ExtendedPages);

    /// <summary>The sprites the PPU draws, in sprite order, also those outside the screen.</summary>
    public VideoSprite[] DescribeSprites()
    {
        LoadRegisters();
        return _renderer.DescribeSprites(Registers, Sprites);
    }

    /// <summary>A tile of a page.</summary>
    /// <param name="page">A page of <see cref="DescribePages"/> that is no bitmap.</param>
    /// <param name="cell">Its place in the map, row by row.</param>
    public VideoTile DescribeTile(VideoPage page, int cell)
    {
        ArgumentNullException.ThrowIfNull(page);
        ArgumentOutOfRangeException.ThrowIfNegative(cell);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(cell, page.Cells);
        LoadRegisters();
        return _renderer.DescribeTile(page, cell);
    }

    // The renderer takes its settings from the registers when it draws.
    private void LoadRegisters() => Render(new uint[Width * Height], 0, 1);
}
