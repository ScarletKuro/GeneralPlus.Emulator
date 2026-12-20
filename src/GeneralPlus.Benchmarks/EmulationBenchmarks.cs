// SPDX-License-Identifier: GPL-2.0-or-later
using BenchmarkDotNet.Attributes;
using GeneralPlus.Core.Chips.Gpl951xx;

namespace GeneralPlus.Benchmarks;

[MemoryDiagnoser]
public abstract class EmulationBenchmarks
{
    private const int FramesPerSecond = 30;
    private Gpl951xx _machine = null!;

    [Params(4)]
    public int Seconds { get; set; }

    // Each macrobenchmark invocation starts from the same emulated state.
    // BenchmarkDotNet excludes construction and ROM/save loading from timing.
    [IterationSetup]
    public void Setup()
    {
        _machine = CreateMachine();
    }

    [Benchmark]
    public ulong Run()
    {
        for (int frame = 0; frame < Seconds * FramesPerSecond; frame++)
        {
            _machine.RunFrame();
        }
        return _machine.Instructions - _machine.SkippedLoopInstructions;
    }

    protected abstract Gpl951xx CreateMachine();
}
