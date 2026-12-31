// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Core.Chips.Gpl162;

/// <summary>
/// What firmware uses of the chip's internal ROM: the constants of the vendor's 16 kHz speech
/// and music decoder, which programs bring along without its tables.
/// </summary>
/// <remarks>
/// The decoder is ITU-T G.722.1. Its tables are computed or come from that recommendation, and
/// only their addresses follow the vendor's ROM, so no copy of it is needed. Every other word
/// reads zero: the loaders, drivers and other decoders of the real ROM are missing.
/// </remarks>
internal static class InternalRom
{
    private const int Start = 0x8000;
    private const int ExpectedBits = 0x8aa1;
    private const int CosineKernel = 0x8aa9;
    private const int Rotations = 0x8b0d;
    private const int StepSizes = 0x9000;
    private const int VectorSizes = 0x902a;
    private const int VectorCounts = 0x9032;
    private const int Window = 0x903a;
    private const int PowerTrees = 0x92e8;
    private const int Centroids = 0x953e;
    private const int NoiseLevels = 0x95be;
    private const int End = 0x95c1;

    private const int KernelSize = 10;
    private const int LargestRotation = 160;
    private const int WindowSteps = 320;
    // The transforms' scales, which the recommendation leaves to the decoder's fixed-point format.
    // They were fitted to a dump of the internal ROM. Every rounded word of the first two tables
    // equals it only for scales within 29490.85-29491.33 and 18427.000-18427.002. The window
    // truncates, and this scale leaves one word a step off. A rounder number changes the tables.
    private const double KernelScale = 29491;
    private const double RotationScale = 18427.001;
    private const double WindowScale = 18095.72;

    private static readonly ushort[] Tables = CreateTables();

    /// <summary>Fills memory from 0x8000 on with as much of the internal ROM as fits.</summary>
    public static void CopyTo(Span<ushort> memory)
    {
        memory.Clear();
        Span<ushort> tables = memory[Math.Min(ExpectedBits - Start, memory.Length)..];
        Tables.AsSpan(0, Math.Min(Tables.Length, tables.Length)).CopyTo(tables);
    }

    private static ushort[] CreateTables()
    {
        var tables = new ushort[End - ExpectedBits];
        Place(tables, ExpectedBits, [52, 47, 43, 37, 29, 22, 16, 0]);
        Place(tables, CosineKernel, CreateCosineKernel());
        Place(tables, Rotations, CreateRotations());
        Place(tables, StepSizes, CreateStepSizes());
        Place(tables, VectorSizes, [2, 2, 2, 4, 4, 5, 5, 1]);
        Place(tables, VectorCounts, [10, 10, 10, 5, 5, 4, 4, 20]);
        Place(tables, Window, CreateWindow());
        Place(tables, PowerTrees, SpeechCodeTables.PowerTrees);
        Place(tables, Centroids, SpeechCodeTables.Centroids);
        Place(tables, NoiseLevels, [5793, 8192, 23170]);
        return tables;
    }

    private static void Place(ushort[] tables, int address, ReadOnlySpan<short> values)
    {
        for (int i = 0; i < values.Length; i++)
        {
            tables[address - ExpectedBits + i] = (ushort)values[i];
        }
    }

    private static short[] CreateCosineKernel()
    {
        var kernel = new short[KernelSize * KernelSize];
        for (int i = 0; i < kernel.Length; i++)
        {
            int row = i / KernelSize;
            int column = i % KernelSize;
            kernel[i] = Rounded(KernelScale * Math.Cos(((2 * row) + 1) * ((2 * column) + 1) * Math.PI / (4 * KernelSize)));
        }
        return kernel;
    }

    /// <summary>The butterflies between the stages of the inverse transform, one group for each stage.</summary>
    private static short[] CreateRotations()
    {
        var rotations = new List<short>();
        for (int steps = KernelSize; steps <= LargestRotation; steps *= 2)
        {
            for (int i = 0; i < steps; i++)
            {
                double angle = ((2 * i) + 1) * Math.PI / (8 * steps);
                short cosine = Rounded(RotationScale * Math.Cos(angle));
                short sine = Rounded(RotationScale * Math.Sin(angle));
                rotations.AddRange(i % 2 == 0
                    ? [cosine, sine, (short)-sine, cosine]
                    : [cosine, (short)-sine, (short)-sine, (short)-cosine]);
            }
        }
        return [.. rotations];
    }

    /// <summary>Half powers of two, from the first that does not round to zero.</summary>
    private static short[] CreateStepSizes()
    {
        var sizes = new short[32];
        for (int i = 0; i < sizes.Length; i++)
        {
            sizes[i] = Rounded(Math.Pow(2, (i - 2) / 2.0));
        }
        return sizes;
    }

    /// <summary>The sine window, as pairs of a rising and a falling half.</summary>
    private static short[] CreateWindow()
    {
        var window = new short[2 * WindowSteps];
        for (int i = 0; i < WindowSteps / 2; i++)
        {
            double angle = (i + 0.5) * Math.PI / (2 * WindowSteps);
            var rising = (short)(WindowScale * Math.Sin(angle));
            var falling = (short)(WindowScale * Math.Cos(angle));
            window[2 * i] = rising;
            window[(2 * i) + 1] = falling;
            int mirrored = 2 * (WindowSteps - 1 - i);
            window[mirrored] = falling;
            window[mirrored + 1] = (short)-rising;
        }
        return window;
    }

    private static short Rounded(double value) => (short)Math.Round(value, MidpointRounding.AwayFromZero);
}
