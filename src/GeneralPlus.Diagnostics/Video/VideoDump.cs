// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Machine;
using GeneralPlus.Core.Peripherals.Video;

namespace GeneralPlus.Diagnostics.Video;

/// <summary>Writes the layers of a stopped machine's picture as separate PNG files.</summary>
public static class VideoDump
{
    private const int Colors = 0x400;
    private const int ColorsPerRow = 64;
    private const int Swatch = 8;

    /// <summary>
    /// Writes picture.png (what the registers describe), page-N.png of each enabled page,
    /// sprites.png and palette.png (64 entries a row from entry 0).
    /// </summary>
    /// <param name="machine">The stopped machine.</param>
    /// <param name="video">Its picture.</param>
    /// <param name="directory">A new directory.</param>
    /// <returns>The files' names.</returns>
    /// <exception cref="IOException">The directory exists.</exception>
    public static string[] Write(IMachine machine, VideoInspector video, string directory)
    {
        ArgumentNullException.ThrowIfNull(machine);
        ArgumentNullException.ThrowIfNull(video);
        if (Path.Exists(directory))
        {
            throw new IOException($"{directory} exists; name a new directory.");
        }
        Directory.CreateDirectory(directory);
        var files = new List<string>();
        void Picture(string name, uint[] pixels)
        {
            PngWriter.Write(Path.Combine(directory, name), pixels, machine.PixelWidth, machine.PixelHeight);
            files.Add(name);
        }
        Picture("picture.png", video.Picture());
        foreach (VideoPage page in video.Pages.Where(page => page.Enabled))
        {
            Picture($"page-{page.Number}.png", video.PagePicture(page));
        }
        Picture("sprites.png", video.SpritePicture());
        PngWriter.Write(Path.Combine(directory, "palette.png"), Palette(video.State.Colors()), ColorsPerRow * Swatch,
            Colors / ColorsPerRow * Swatch);
        files.Add("palette.png");
        return [.. files];
    }

    private static uint[] Palette(ushort[] palette)
    {
        var pixels = new uint[Colors * Swatch * Swatch];
        for (int i = 0; i < pixels.Length; i++)
        {
            int column = i % (ColorsPerRow * Swatch) / Swatch;
            int row = i / (ColorsPerRow * Swatch) / Swatch;
            uint color = palette[(row * ColorsPerRow) + column];
            pixels[i] = 0xff000000 | (((color >> 10) & 31) << 19) | (((color >> 5) & 31) << 11) | ((color & 31) << 3);
        }
        return pixels;
    }
}
