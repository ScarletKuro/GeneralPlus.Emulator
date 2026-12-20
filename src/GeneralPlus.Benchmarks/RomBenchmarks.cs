// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Benchmarks;

public class RomBenchmarks : EmulationBenchmarks
{
    protected override Gpl951xx CreateMachine()
    {
        string rom = Environment.GetEnvironmentVariable("GENERALPLUS_BENCHMARK_ROM")
            ?? throw new InvalidOperationException("Set GENERALPLUS_BENCHMARK_ROM to the ROM to benchmark.");
        return RomWorkload.CreateMachine(rom,
            Environment.GetEnvironmentVariable("GENERALPLUS_BENCHMARK_BOOT"),
            Environment.GetEnvironmentVariable("GENERALPLUS_BENCHMARK_SAVE"));
    }
}
