// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using System.Globalization;
using GeneralPlus.RuntimeBench;

// Emulates the embedded game for a fixed number of emulated seconds per run,
// from a fresh machine each time, and prints the median host time. The same
// program runs as a Native AOT console (GeneralPlus.RuntimeBench) and as
// WebAssembly AOT under Node.js (GeneralPlus.RuntimeBench.Wasm), where
// --compiled runs guest code as generated WebAssembly. Checking generated code
// against the interpreter is tool/GeneralPlus.CompilationCheck's job.
var options = BenchmarkOptions.Parse(args);
if (options is null)
{
    Console.Error.WriteLine("usage: [--seconds N] [--runs N] [--compiled]   (the game and save are embedded at build time)");
    return 1;
}
BenchmarkWorkload workload;
try
{
    workload = BenchmarkWorkload.Load();
}
catch (InvalidOperationException exception)
{
    Console.Error.WriteLine(exception.Message);
    return 1;
}

if (options.Compiled)
{
#if RUNTIMEBENCH_BROWSER
    workload.BlockCompiler = GeneralPlus.Web.Compilation.BrowserBlockCompiler.Create();
#endif
    if (workload.BlockCompiler is null)
    {
        Console.Error.WriteLine("Compiled code is not available in this runtime.");
        return 1;
    }
}

int frames = options.Seconds * BenchmarkWorkload.FramesPerSecond;
// The first machine warms the code up and gives the state every run must reach.
BenchmarkResult first = workload.Run(frames);
Console.WriteLine($"state={first.State}");
if (options.Compiled)
{
    Console.WriteLine($"compiled_blocks={first.CompiledBlocks} uncompilable_blocks={first.UncompilableBlocks} interpreted_again={first.InterpretedAgainBlocks}");
}
var times = new List<double>();
for (int run = 0; run < options.Runs; run++)
{
    var watch = Stopwatch.StartNew();
    BenchmarkResult result = workload.Run(frames);
    times.Add(watch.Elapsed.TotalMilliseconds);
    if (result.State != first.State)
    {
        Console.Error.WriteLine($"Run {run + 1} reached state {result.State}, not {first.State}: emulation is not deterministic.");
        return 2;
    }
}
times.Sort();
string all = string.Join(' ', times.Select(time => time.ToString("F0", CultureInfo.InvariantCulture)));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"median_ms={times[times.Count / 2]:F0} min_ms={times[0]:F0} runs={all}"));
return 0;
