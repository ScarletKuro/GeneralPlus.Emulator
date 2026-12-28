// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>Converts whole rows of pixels between RGB565 and opaque 32-bit colours.</summary>
internal static class Rgb565
{
    /// <summary>Widens RGB565 pixels; the upper bits of each colour repeat in its new lower ones.</summary>
    /// <param name="source">The RGB565 pixels.</param>
    /// <param name="target">The 0xffrrggbb pixels, at least as many.</param>
    public static void Expand(ReadOnlySpan<ushort> source, Span<uint> target)
    {
        target = target[..source.Length];
        int converted = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ReadOnlySpan<Vector128<ushort>> words = MemoryMarshal.Cast<ushort, Vector128<ushort>>(source);
            Span<Vector128<uint>> colors = MemoryMarshal.Cast<uint, Vector128<uint>>(target);
            for (int i = 0; i < words.Length; i++)
            {
                (Vector128<uint> lower, Vector128<uint> upper) = Vector128.Widen(words[i]);
                colors[2 * i] = Expand(lower);
                colors[2 * i + 1] = Expand(upper);
            }
            converted = words.Length * Vector128<ushort>.Count;
        }
        for (int i = converted; i < source.Length; i++)
        {
            target[i] = Expand(source[i]);
        }
    }

    /// <summary>Drops the lower bits of each colour.</summary>
    /// <param name="source">The 0xffrrggbb pixels.</param>
    /// <param name="target">The RGB565 pixels, at least as many.</param>
    public static void Pack(ReadOnlySpan<uint> source, Span<ushort> target)
    {
        target = target[..source.Length];
        int converted = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ReadOnlySpan<Vector128<uint>> colors = MemoryMarshal.Cast<uint, Vector128<uint>>(source);
            Span<Vector128<ushort>> words = MemoryMarshal.Cast<ushort, Vector128<ushort>>(target);
            for (int i = 0; i < words.Length; i++)
            {
                words[i] = Vector128.Narrow(Pack(colors[2 * i]), Pack(colors[2 * i + 1]));
            }
            converted = words.Length * Vector128<ushort>.Count;
        }
        for (int i = converted; i < source.Length; i++)
        {
            target[i] = (ushort)Pack(source[i]);
        }
    }

    private static uint Expand(uint word)
    {
        return 0xff000000
            | (word & 0xf800) << 8 | (word & 0xe000) << 3
            | (word & 0x07e0) << 5 | (word & 0x0600) >> 1
            | (word & 0x001f) << 3 | (word & 0x001c) >> 2;
    }

    private static Vector128<uint> Expand(Vector128<uint> word)
    {
        return Vector128.Create(0xff000000)
            | (word & Vector128.Create(0xf800u)) << 8 | (word & Vector128.Create(0xe000u)) << 3
            | (word & Vector128.Create(0x07e0u)) << 5 | (word & Vector128.Create(0x0600u)) >>> 1
            | (word & Vector128.Create(0x001fu)) << 3 | (word & Vector128.Create(0x001cu)) >>> 2;
    }

    private static uint Pack(uint color)
    {
        return color >> 8 & 0xf800 | color >> 5 & 0x07e0 | color >> 3 & 0x001f;
    }

    private static Vector128<uint> Pack(Vector128<uint> color)
    {
        return color >>> 8 & Vector128.Create(0xf800u) | color >>> 5 & Vector128.Create(0x07e0u) | color >>> 3 & Vector128.Create(0x001fu);
    }
}
