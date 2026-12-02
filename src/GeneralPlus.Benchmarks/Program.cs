// SPDX-License-Identifier: GPL-2.0-or-later
using System.Diagnostics;
using GeneralPlus.Core.Hardware;

namespace GeneralPlus.Benchmarks;

/// <summary>
/// Measures emulation cost: host time per emulated second, nanoseconds per
/// executed instruction and bytes allocated per emulated second, as the
/// median of repeated runs after warm-up. Allocations matter most under
/// WebAssembly, whose garbage collector runs on the emulation thread.
/// </summary>
internal static class Program
{
    private const int FramesPerSecond = 30;

    private static int Main(string[] arguments)
    {
        if (arguments.Length == 0 || arguments[0] is not ("synthetic" or "rom"))
        {
            Console.WriteLine("Usage: GeneralPlus.Benchmarks synthetic [--seconds N] [--repeat N]");
            Console.WriteLine("       GeneralPlus.Benchmarks rom --rom ROM [--boot BIOS] [--save SAV] [--seconds N] [--repeat N]");
            Console.WriteLine("Omit --boot for independent mode. Saves are copied, never modified.");
            return 1;
        }
        Dictionary<string, string> options = ParseOptions(arguments.AsSpan(1));
        int seconds = int.Parse(options.GetValueOrDefault("--seconds", "4"));
        int repeat = int.Parse(options.GetValueOrDefault("--repeat", "5"));
        Func<Gpl951xx> create = arguments[0] == "synthetic"
            ? SyntheticWorkload.CreateMachine
            : () => RomWorkload.CreateMachine(options["--rom"], options.GetValueOrDefault("--boot"), options.GetValueOrDefault("--save"));

        // Warm up so the JIT has compiled optimized code before measuring.
        Run(create(), seconds: 2);
        var results = new List<(double HostMilliseconds, double NanosecondsPerInstruction, double AllocatedBytes)>();
        for (int run = 0; run < repeat; run++)
        {
            results.Add(Run(create(), seconds));
        }
        double host = Median(results.Select(result => result.HostMilliseconds));
        double perInstruction = Median(results.Select(result => result.NanosecondsPerInstruction));
        double allocated = Median(results.Select(result => result.AllocatedBytes));
        Console.WriteLine($"{arguments[0]}: {host:F0} ms host per emulated second, {perInstruction:F2} ns per executed instruction"
            + $", {allocated / 1024:F0} KiB allocated per emulated second (median of {repeat})");
        return 0;
    }

    private static (double HostMilliseconds, double NanosecondsPerInstruction, double AllocatedBytes) Run(Gpl951xx machine, int seconds)
    {
        ulong executedBefore = machine.Instructions - machine.SkippedLoopInstructions;
        long allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var stopwatch = Stopwatch.StartNew();
        for (int frame = 0; frame < seconds * FramesPerSecond; frame++)
        {
            machine.RunFrame();
        }
        stopwatch.Stop();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        ulong executed = machine.Instructions - machine.SkippedLoopInstructions - executedBefore;
        double elapsed = stopwatch.Elapsed.TotalNanoseconds;
        return (elapsed / 1e6 / seconds, executed == 0 ? 0 : elapsed / executed, (double)allocated / seconds);
    }

    private static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        return sorted[sorted.Length / 2];
    }

    private static Dictionary<string, string> ParseOptions(ReadOnlySpan<string> arguments)
    {
        var options = new Dictionary<string, string>();
        for (int index = 0; index + 1 < arguments.Length; index += 2)
        {
            options[arguments[index]] = arguments[index + 1];
        }
        return options;
    }
}
