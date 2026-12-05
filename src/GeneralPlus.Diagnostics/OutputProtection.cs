// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

/// <summary>Guards tools against writing their outputs over the files they read.</summary>
public static class OutputProtection
{
    /// <summary>Throws when any output path names the same file as an input, comparing full paths as the file system does.</summary>
    /// <param name="outputs">Paths the tool will write.</param>
    /// <param name="inputs">Paths the tool reads, such as the ROM, save, script and baselines; null entries are skipped.</param>
    /// <exception cref="ArgumentException">An output is also an input.</exception>
    public static void EnsureDistinct(IEnumerable<string> outputs, IEnumerable<string?> inputs)
    {
        StringComparer comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var sources = inputs.Where(path => path is not null).Select(path => Path.GetFullPath(path!)).ToHashSet(comparer);
        foreach (string output in outputs)
        {
            if (sources.Contains(Path.GetFullPath(output)))
            {
                throw new ArgumentException("Output must not overwrite an input or baseline: " + output);
            }
        }
    }
}
