// SPDX-License-Identifier: GPL-2.0-or-later
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Benchmarks;

public class SyntheticBenchmarks : EmulationBenchmarks
{
    protected override Gpl951xx CreateMachine()
    {
        return SyntheticWorkload.CreateMachine();
    }
}
