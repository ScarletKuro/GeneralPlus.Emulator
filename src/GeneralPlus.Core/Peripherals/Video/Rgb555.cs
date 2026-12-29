// SPDX-License-Identifier: GPL-2.0-or-later
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace GeneralPlus.Core.Peripherals.Video;

/// <summary>Converts RGB555 pixels, whose top bit is clear.</summary>
internal static class Rgb555
{
    /// <summary>Converts pixels to RGB565, where green has one more bit, which repeats its highest one.</summary>
    /// <param name="source">The RGB555 pixels.</param>
    /// <param name="target">The converted pixels, at least as many.</param>
    public static void ToRgb565(ReadOnlySpan<ushort> source, Span<ushort> target)
    {
        target = target[..source.Length];
        int converted = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            ReadOnlySpan<Vector128<ushort>> words = MemoryMarshal.Cast<ushort, Vector128<ushort>>(source);
            Span<Vector128<ushort>> pixels = MemoryMarshal.Cast<ushort, Vector128<ushort>>(target);
            for (int i = 0; i < words.Length; i++)
            {
                Vector128<ushort> word = words[i];
                pixels[i] = ((word & Vector128.Create((ushort)0x7fe0)) << 1)
                    | (word & Vector128.Create((ushort)0x0200)) >>> 4
                    | (word & Vector128.Create((ushort)0x001f));
            }
            converted = words.Length * Vector128<ushort>.Count;
        }
        for (int i = converted; i < source.Length; i++)
        {
            int word = source[i];
            target[i] = (ushort)(((word & 0x7fe0) << 1) | ((word & 0x0200) >> 4) | (word & 0x001f));
        }
    }
}
