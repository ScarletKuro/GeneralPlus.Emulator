// SPDX-License-Identifier: GPL-2.0-or-later
namespace GeneralPlus.Diagnostics;

public static class OutputProtection
{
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
