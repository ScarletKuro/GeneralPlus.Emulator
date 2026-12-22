// SPDX-License-Identifier: GPL-2.0-or-later
using System.Globalization;
using System.Runtime.CompilerServices;
using GeneralPlus.RuntimeBench;

// Emulates a game for a fixed number of emulated seconds per run and prints
// the median host time. With an input scenario, it plays to the scenario's
// last seconds once, and each run times those from there, so the measurement
// covers the gameplay the scenario reaches; without one, each run boots a
// fresh machine. The
// same program runs as a Native AOT console (GeneralPlus.RuntimeBench) and as
// WebAssembly AOT under Node.js (GeneralPlus.RuntimeBench.Wasm), where
// --compiled runs guest code as generated WebAssembly. Built with
// -p:PublishAot=false it runs under the JIT, where --compiled generates IL. Checking generated code
// against the interpreter is tool/GeneralPlus.CompilationCheck's job.
var options = BenchmarkOptions.Parse(args);
if (options is null)
{
    Console.Error.WriteLine(BenchmarkOptions.Usage);
    return 1;
}
byte[]? game = HostFiles.Read(options.Game);
byte[]? save = options.Save is null ? null : HostFiles.Read(options.Save);
byte[]? script = options.Script is null ? null : HostFiles.Read(options.Script);
string? missing = game is null ? options.Game
    : options.Save is not null && save is null ? options.Save
    : options.Script is not null && script is null ? options.Script
    : null;
if (game is null || missing is not null)
{
    Console.Error.WriteLine($"Cannot read {missing}.");
    return 1;
}
BenchmarkWorkload workload;
try
{
    workload = BenchmarkWorkload.Load(game, save, script);
}
catch (FormatException exception)
{
    Console.Error.WriteLine($"Cannot use {options.Script}: {exception.Message}");
    return 1;
}

if (options.Compiled)
{
#if RUNTIMEBENCH_BROWSER
    workload.BlockCompiler = GeneralPlus.Web.Compilation.BrowserBlockCompiler.Create();
#else
    workload.BlockCompiler = RuntimeFeature.IsDynamicCodeCompiled ? GeneralPlus.Compilation.IL.ILBlockCompiler.Create() : null;
#endif
    if (workload.BlockCompiler is null)
    {
        Console.Error.WriteLine("Compiled code is not available in this runtime.");
        return 1;
    }
}

int timedFrames = options.Seconds * BenchmarkWorkload.FramesPerSecond;
int frames = workload.Frames(timedFrames);
if (timedFrames > frames)
{
    Console.Error.WriteLine($"The scenario runs {frames} frames, fewer than the {timedFrames} to time.");
    return 1;
}
// The first run warms the code up and gives the state every run must reach.
BenchmarkSection section = workload.OpenSection(frames, timedFrames);
BenchmarkResult first = section.Run();
Console.WriteLine($"state={first.State}");
if (options.Compiled)
{
    Console.WriteLine($"compiled_blocks={first.CompiledBlocks} uncompilable_blocks={first.UncompilableBlocks} interpreted_again={first.InterpretedAgainBlocks}");
}
var times = new List<double>();
int replayed = 0;
for (int run = 0; run < options.Runs; run++)
{
    if (!section.TryRewind())
    {
        section.Close();
        section = workload.OpenSection(frames, timedFrames);
        replayed++;
    }
    BenchmarkResult result = section.Run();
    times.Add(result.Milliseconds);
    if (result.State != first.State)
    {
        Console.Error.WriteLine($"Run {run + 1} reached state {result.State}, not {first.State}: emulation is not deterministic.");
        return 2;
    }
}
section.Close();
if (replayed > 0 && frames > timedFrames)
{
    Console.WriteLine($"replayed_runs={replayed}");
}
times.Sort();
string all = string.Join(' ', times.Select(time => time.ToString("F0", CultureInfo.InvariantCulture)));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"median_ms={times[times.Count / 2]:F0} min_ms={times[0]:F0} runs={all}"));
return 0;
