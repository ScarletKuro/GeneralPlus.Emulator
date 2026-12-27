// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using GeneralPlus.Core.Cpu;

namespace GeneralPlus.Diagnostics.Debugging;

/// <summary>Names of the CPU's interrupt inputs: <c>fiq</c> and <c>irq0</c> through <c>irq7</c>.</summary>
public static class InterruptLine
{
    private const int IrqCount = 8;

    /// <summary>Every input line that can interrupt the CPU.</summary>
    public static IReadOnlyList<int> All { get; } = [UnspCpu.FiqLine, .. Enumerable.Range(UnspCpu.Irq0Line, IrqCount)];

    /// <summary>The name of an input line.</summary>
    public static string Name(int line) => line == UnspCpu.FiqLine
        ? "fiq"
        : string.Create(CultureInfo.InvariantCulture, $"irq{line - UnspCpu.Irq0Line}");

    /// <summary>The input line with a name.</summary>
    /// <exception cref="ArgumentException">No interrupt has that name.</exception>
    public static int Parse(string name)
    {
        foreach (int line in All)
        {
            if (string.Equals(Name(line), name, StringComparison.OrdinalIgnoreCase))
            {
                return line;
            }
        }
        throw new ArgumentException($"Unknown interrupt '{name}': use fiq or irq0 through irq7.", nameof(name));
    }
}
