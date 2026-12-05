// SPDX-License-Identifier: GPL-2.0-or-later
using BenchmarkDotNet.Running;

namespace GeneralPlus.Benchmarks;

internal static class Program
{
    private static int Main(string[] arguments)
    {
        var summaries = BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(arguments);
        return summaries.Any(summary => summary.HasCriticalValidationErrors
            || summary.Reports.Any(report => !report.Success)) ? 1 : 0;
    }
}
