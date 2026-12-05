// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Benchmarks;

public class SyntheticBenchmarks : EmulationBenchmarks
{
    protected override Gpl951xx CreateMachine()
    {
        return SyntheticWorkload.CreateMachine();
    }
}
