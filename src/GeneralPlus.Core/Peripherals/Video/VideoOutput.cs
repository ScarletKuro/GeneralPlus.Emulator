// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>Converts finished pictures for displays that store pixels differently.</summary>
public static class VideoOutput
{
    /// <summary>Converts 0xaarrggbb pixels to words whose bytes in memory are red, green, blue and alpha.</summary>
    /// <param name="source">The pixels of a machine.</param>
    /// <param name="target">The converted pixels, at least as many.</param>
    public static void ToRgba(ReadOnlySpan<uint> source, Span<uint> target)
    {
        target = target[..source.Length];
        int converted = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ReadOnlySpan<Vector128<byte>> pixels = MemoryMarshal.Cast<uint, Vector128<byte>>(source);
            Span<Vector128<byte>> colors = MemoryMarshal.Cast<uint, Vector128<byte>>(target);
            for (int i = 0; i < pixels.Length; i++)
            {
                colors[i] = Vector128.Shuffle(pixels[i], Vector128.Create((byte)2, 1, 0, 3, 6, 5, 4, 7, 10, 9, 8, 11, 14, 13, 12, 15));
            }
            converted = pixels.Length * Vector128<uint>.Count;
        }
        for (int i = converted; i < source.Length; i++)
        {
            uint pixel = source[i];
            target[i] = (pixel & 0xff00ff00) | ((pixel >> 16) & 0xff) | ((pixel & 0xff) << 16);
        }
    }
}
