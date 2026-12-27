// SPDX-License-Identifier: GPL-2.0-or-later
using System.Text;
using GeneralPlus.Core.Peripherals.Video;
using GeneralPlus.Diagnostics.Video;

namespace GeneralPlus.Debug;

internal sealed partial class DebugText
{
    /// <summary>The picture's settings and its pages.</summary>
    public string VideoState(VideoInspector video)
    {
        ushort[] registers = video.State.Registers;
        ushort sprites = registers[0x7042];
        int limit = sprites >> 8;
        var text = new StringBuilder(Invariant($"video {video.State.Width}x{video.State.Height}, control {Word(registers[0x707f])}, "));
        text.Append(Invariant($"fade {registers[0x7030] & 0xff}, blend {8 * ((registers[0x702a] & 3) + 1)}/32"));
        foreach (VideoPage page in video.Pages)
        {
            text.Append('\n').Append(Page(page));
        }
        text.Append((sprites & 1) == 0 ? "\nsprites off"
            : Invariant($"\nsprites on, control {Word(sprites)}, {(limit == 0 ? 256 : limit)} slots, {video.Sprites.Length} used"));
        return text.ToString();
    }

    /// <summary>The sprites that have a pixel on the screen.</summary>
    public static string VideoSprites(VideoInspector video)
    {
        int[] coverage = video.SpriteCoverage();
        int shown = coverage.Count(pixels => pixels != 0);
        var text = new StringBuilder(Invariant($"sprites {shown} on the screen, {coverage.Length - shown} outside it or transparent"));
        for (int i = 0; i < coverage.Length; i++)
        {
            if (coverage[i] != 0)
            {
                text.Append('\n').Append(Sprite(video.Sprites[i])).Append(Invariant($", {coverage[i]} pixels"));
            }
        }
        return text.ToString();
    }

    /// <summary>What has a pixel at a place, the topmost first.</summary>
    public static string VideoPixel(VideoPixel pixel)
    {
        var text = new StringBuilder(Invariant($"pixel {pixel.X} {pixel.Y} #{pixel.Shown & 0xffffff:x6}"));
        if (pixel.Drawn != pixel.Shown)
        {
            text.Append(Invariant($", but the registers now give #{pixel.Drawn & 0xffffff:x6}: the screen shows an earlier picture or line"));
        }
        if (pixel.Sources.Length == 0)
        {
            text.Append("\n  nothing: the black backdrop");
        }
        foreach (VideoSource source in pixel.Sources)
        {
            text.Append(source.Visible ? "\n  shown   " : "\n  covered ");
            text.Append(source.Sprite is { } sprite ? Sprite(sprite) : Place(source));
            text.Append(source.PaletteIndex is int index
                ? Invariant($"; palette entry {index:x3} = {source.Color:x4}")
                : source.Color == 0 ? "; black or transparent" : Invariant($"; colour {source.Color:x4}"));
        }
        return text.ToString();
    }

    private static string Place(VideoSource source)
    {
        if (source.Tile is not { } tile)
        {
            return Invariant($"page {source.Page?.Number} bitmap{(source.Blend ? ", blended" : "")}");
        }
        return Invariant($"page {source.Page?.Number} tile {tile.Number:x4} at column {tile.Column} row {tile.Row}, ")
            + Invariant($"map {tile.MapAddress:x6}, graphics {tile.GraphicsAddress:x6}{Marks(tile.FlipX, tile.FlipY, tile.Blend)}");
    }

    private static string Page(VideoPage page)
    {
        if (!page.Enabled)
        {
            return Invariant($"page {page.Number} off");
        }
        string layout = page.Bitmap ? "bitmap" : Invariant($"tiles {page.TileWidth}x{page.TileHeight}");
        var text = new StringBuilder(Invariant($"page {page.Number} priority {page.Priority}, {page.Width}x{page.Height}, {layout} {page.BitsPerPixel}bpp, "));
        text.Append(Invariant($"scroll {(short)page.ScrollX} {(short)page.ScrollY}, map {page.MapAddress:x6}, attributes {page.AttributeMapAddress:x6}, "));
        text.Append(Invariant($"graphics {page.GraphicsAddress:x6}, palette {page.PaletteBase:x3}, registers {page.Attributes:x4} {page.Control:x4}"));
        text.Append((page.Control & 0x10) != 0 ? ", line movement" : "");
        text.Append((page.Control & 0x20) == 0 || page.Number == 2 ? "" : page.Number == 1 ? ", horizontal compression" : ", rotation");
        text.Append((page.Control & 0x40) != 0 ? ", vertical compression" : "");
        return text.ToString();
    }

    private static string Sprite(VideoSprite sprite)
    {
        string drawn = sprite.DrawWidth == sprite.Width && sprite.DrawHeight == sprite.Height ? ""
            : Invariant($" zoomed to {sprite.DrawWidth}x{sprite.DrawHeight}");
        string turned = sprite.Angle == 0 ? "" : Invariant($" turned {sprite.Angle * 5.625} degrees");
        string mosaic = sprite.Mosaic == 1 ? "" : Invariant($" mosaic {sprite.Mosaic}x{sprite.Mosaic}");
        return Invariant($"sprite {sprite.Index} priority {sprite.Priority} at {sprite.X} {sprite.Y}, {sprite.Width}x{sprite.Height} {sprite.BitsPerPixel}bpp{drawn}{turned}{mosaic}, ")
            + Invariant($"tile {sprite.Tile:x4}, graphics {sprite.GraphicsAddress:x6}, palette {sprite.PaletteOffset:x3}{Marks(sprite.FlipX, sprite.FlipY, sprite.Blend)}");
    }

    private static string Marks(bool flipX, bool flipY, bool blend)
    {
        return (flipX ? ", flipped x" : "") + (flipY ? ", flipped y" : "") + (blend ? ", blended" : "");
    }
}
